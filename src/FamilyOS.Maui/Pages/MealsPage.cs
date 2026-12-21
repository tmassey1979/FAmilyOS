using Microsoft.Maui.Layouts;
using FamilyOS.Maui.Services;
using FamilyOS.Maui.Controls;

namespace FamilyOS.Maui.Pages;

/// <summary>Weekly household meal planner and reusable recipe collection.</summary>
public sealed class MealsPage : ContentPage
{
    private static readonly string[] Slots = ["Breakfast", "Lunch", "Dinner", "Snack"];
    private readonly MealsApiClient _api;
    private readonly FamilyApiClient _family;
    private bool _canReviewMeals;
    private bool _isChildMember;
    private bool _isTeenMember;
    private readonly Label _pageTitle = new() { Text = "Meals", FontSize = 26, FontAttributes = FontAttributes.Bold };
    private readonly Label _pageSubtitle = new() { FontSize = 14, LineBreakMode = LineBreakMode.WordWrap };
    private readonly Label _participationHint = new() { FontSize = 12, LineBreakMode = LineBreakMode.WordWrap };
    private readonly Button _nominateMealButton = new() { Text = "＋ Suggest a meal for this week" };
    private readonly Button _newRecipeButton = new() { Text = "＋ Create a recipe" };
    private readonly FlexLayout _browseLinks = new() { Direction = FlexDirection.Row, Wrap = FlexWrap.Wrap, AlignItems = FlexAlignItems.Center };
    private readonly VerticalStackLayout _recipeMarketSection = new() { Spacing = 12 };
    private readonly VerticalStackLayout _planItems = new() { Spacing = 12 };
    private readonly VerticalStackLayout _nominationItems = new() { Spacing = 9 };
    private readonly VerticalStackLayout _recipeItems = new() { Spacing = 12 };
    private readonly Button _recipeLoadMore = new() { Text = "Load more recipes", HorizontalOptions = LayoutOptions.Fill };
    private const int RecipeBatchSize = 24;
    private int _recipeTotalCount;
    private readonly SearchBar _recipeSearch = new() { Placeholder = "Search meals, ingredients, or cuisine…", FontSize = 14, HorizontalOptions = LayoutOptions.Fill };
    private readonly FlexLayout _recipeFilters = new() { Direction = FlexDirection.Row, Wrap = FlexWrap.Wrap, AlignItems = FlexAlignItems.Center };
    private readonly Picker _recipeSort = new() { Title = "Sort recipes", HorizontalOptions = LayoutOptions.Fill };
    private List<RecipeDto> _allRecipes = new();
    private List<RecipeMemberPreferenceDto> _recipePreferences = new();
    private CancellationTokenSource? _recipeSearchCts;
    private string? _activeRecipeSearchTerm;
    private string? _activeRecipeTag;
    private bool _activeRecipeFavoritesOnly;
    private string _activeRecipeFilter = "All";
    private readonly Label _status = new() { FontSize = 13 };
    private readonly Button _previous = new() { Text = "‹", WidthRequest = 48, MinimumHeightRequest = 52, Padding = new Thickness(8, 0) };
    private readonly Button _next = new() { Text = "›", WidthRequest = 48, MinimumHeightRequest = 52, Padding = new Thickness(8, 0) };
    private readonly Button _today = new() { Text = "This week" };
    private readonly Button _shopping = new() { Text = "Send ingredients to shopping", HorizontalOptions = LayoutOptions.Fill, MinimumHeightRequest = 52 };
    private DateTime _weekStart = MealMonday(DateTime.UtcNow);
    private bool _loading;

    public MealsPage(MealsApiClient api, FamilyApiClient family)
    {
        _api = api;
        _family = family;
        Title = "Meals";
        _isChildMember = true;
        _browseLinks.IsVisible = false;
        _recipeMarketSection.IsVisible = false;
        _newRecipeButton.IsVisible = false;
        _shopping.IsVisible = false;
        _status.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
        _previous.SetDynamicResource(VisualElement.StyleProperty, "FoSecondaryButtonStyle");
        SemanticProperties.SetDescription(_previous, "Previous week");
        _next.SetDynamicResource(VisualElement.StyleProperty, "FoSecondaryButtonStyle");
        SemanticProperties.SetDescription(_next, "Next week");
        _today.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        _shopping.SetDynamicResource(VisualElement.StyleProperty, "FoPrimaryButtonStyle");
        _previous.Clicked += async (_, _) => { _weekStart = _weekStart.AddDays(-7); await LoadAsync(); };
        _next.Clicked += async (_, _) => { _weekStart = _weekStart.AddDays(7); await LoadAsync(); };
        _today.Clicked += async (_, _) => { _weekStart = MealMonday(DateTime.UtcNow); await LoadAsync(); };
        _shopping.Clicked += async (_, _) => await AddWeekToShoppingAsync();

        _pageTitle.SetDynamicResource(VisualElement.StyleProperty, "TextDisplay");
        _pageSubtitle.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
        _participationHint.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
        var heading = new VerticalStackLayout { Spacing = 4, Children = { _pageTitle, _pageSubtitle } };
        var range = new Grid
        {
            HorizontalOptions = LayoutOptions.Fill,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 8,
            Children = { _previous, _next }
        };
        var weekLabel = new Label { Text = WeekLabel(), HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center, HorizontalOptions = LayoutOptions.Fill, LineBreakMode = LineBreakMode.WordWrap, FontSize = 14 };
        weekLabel.SetDynamicResource(VisualElement.StyleProperty, "TextBodyStrong");
        range.Add(weekLabel, 1, 0);
        _previous.Clicked += (_, _) => weekLabel.Text = WeekLabel();
        _next.Clicked += (_, _) => weekLabel.Text = WeekLabel();
        _today.Clicked += (_, _) => weekLabel.Text = WeekLabel();

        var nominationHeading = Ui.Section("Family meal vote");
        _nominateMealButton.SetDynamicResource(VisualElement.StyleProperty, "FoSecondaryButtonStyle");
        _nominateMealButton.Clicked += async (_, _) => await NominateMealAsync(null);
        var recipeHeading = Ui.Section("Recipe market");
        var recipeSubheading = new Label { Text = "Browse family favorites, find something new, and add ideas to this week’s vote.", FontSize = 13, LineBreakMode = LineBreakMode.WordWrap };
        recipeSubheading.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
        _newRecipeButton.SetDynamicResource(VisualElement.StyleProperty, "FoSecondaryButtonStyle");
        _newRecipeButton.Clicked += async (_, _) => await CreateRecipeAsync();
        _recipeSearch.TextChanged += async (_, e) => await SearchRecipesAsync(e.NewTextValue);
        _recipeLoadMore.SetDynamicResource(VisualElement.StyleProperty, "FoSecondaryButtonStyle");
        _recipeLoadMore.Clicked += async (_, _) => await LoadMoreRecipesAsync();
        _recipeSort.Items.Add("Recommended");
        _recipeSort.Items.Add("Quickest");
        _recipeSort.Items.Add("A to Z");
        _recipeSort.SelectedIndex = 0;
        _recipeSort.SelectedIndexChanged += (_, _) => RenderRecipes();
        foreach (var filter in new[] { "All", "Favorites", "Dinner", "Breakfast", "Lunch", "Quick", "Vegetarian", "Kid-Friendly", "Budget-Friendly", "Family-Favorite", "High-Protein", "Slow-Cooker" })
        {
            var chip = new Button { Text = filter, FontSize = 12, Padding = new Thickness(14, 7), CornerRadius = 18, Margin = new Thickness(0, 0, 8, 8) };
            chip.SetDynamicResource(VisualElement.StyleProperty, filter == "All" ? "FoPrimaryButtonStyle" : "FoSecondaryButtonStyle");
            chip.Clicked += async (_, _) =>
            {
                _activeRecipeFilter = filter;
                foreach (var child in _recipeFilters.Children.OfType<Button>())
                    child.SetDynamicResource(VisualElement.StyleProperty,
                        child.Text == filter ? "FoPrimaryButtonStyle" : "FoSecondaryButtonStyle");
                await SearchRecipesAsync(_recipeSearch.Text);
            };
            _recipeFilters.Children.Add(chip);
        }

        var recipesLink = new Button { Text = "Recipe library", FontSize = 12, Margin = new Thickness(0, 0, 8, 8) };
        recipesLink.SetDynamicResource(VisualElement.StyleProperty, "FoSecondaryButtonStyle");
        recipesLink.Clicked += async (_, _) => await Shell.Current.GoToAsync(nameof(RecipesPage));
        var ingredientsLink = new Button { Text = "Ingredients", FontSize = 12, Margin = new Thickness(0, 0, 8, 8) };
        ingredientsLink.SetDynamicResource(VisualElement.StyleProperty, "FoSecondaryButtonStyle");
        ingredientsLink.Clicked += async (_, _) => await Shell.Current.GoToAsync(nameof(IngredientsPage));
        _browseLinks.Children.Add(recipesLink);
        _browseLinks.Children.Add(ingredientsLink);

        _recipeMarketSection.Children.Add(recipeHeading);
        _recipeMarketSection.Children.Add(recipeSubheading);
        _recipeMarketSection.Children.Add(_newRecipeButton);
        _recipeMarketSection.Children.Add(_recipeSearch);
        _recipeMarketSection.Children.Add(_recipeFilters);
        _recipeMarketSection.Children.Add(_recipeSort);
        _recipeMarketSection.Children.Add(_recipeItems);
        _recipeMarketSection.Children.Add(_recipeLoadMore);

        var content = new VerticalStackLayout
        {
            HorizontalOptions = LayoutOptions.Fill,
            Padding = new Thickness(16, 12, 16, 24),
            Spacing = 14,
            Children =
            {
                heading, range, _browseLinks, _today, _shopping, _status,
                Ui.Section("This week's plan"), _planItems,
                nominationHeading, _participationHint, _nominateMealButton, _nominationItems,
                _recipeMarketSection
            }
        };
        Content = new RefreshView
        {
            Content = new ScrollView { Content = content, Orientation = ScrollOrientation.Vertical, HorizontalOptions = LayoutOptions.Fill, VerticalOptions = LayoutOptions.Fill },
            Command = new Command(async () => await LoadAsync())
        };
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_planItems.Children.Count == 0 && !_loading)
            await LoadAsync();
    }

    private async Task LoadAsync()
    {
        if (_loading) return;
        _loading = true;
        SetBusy(true);
        _status.Text = "Loading this week's meals…";
        try
        {
            // Meal decisions are reserved for household adults, matching the API authorization rule.
            try
            {
                var family = await _family.GetMyFamilyAsync();
                var role = family.Members.FirstOrDefault(member => member.Id == family.CurrentMemberId)?.Role;
                _isTeenMember = string.Equals(role, "Teen", StringComparison.OrdinalIgnoreCase);
                _canReviewMeals = string.Equals(role, "Owner", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(role, "Adult", StringComparison.OrdinalIgnoreCase);
                _isChildMember = !_isTeenMember && !_canReviewMeals;
            }
            catch
            {
                // Unknown roles get the most limited, read-only youth presentation.
                _isChildMember = true;
                _isTeenMember = false;
                _canReviewMeals = false;
            }

            _pageTitle.Text = _isChildMember ? "Meals I like" : _isTeenMember ? "Meal planning" : "Meals";
            _pageSubtitle.Text = _isChildMember
                ? "See what’s on the menu and vote for meals you’d enjoy."
                : _isTeenMember
                    ? "Share ideas and help shape the family’s weekly plan."
                    : "Plan the week together.";
            _participationHint.Text = _isChildMember || _isTeenMember
                ? "Everyone can suggest and vote. Adults make the final plan."
                : "Everyone can suggest and vote. Parents make the final plan.";
            _nominateMealButton.Text = _isChildMember ? "Suggest a meal" : "Suggest a meal for this week";
            _browseLinks.IsVisible = !_isChildMember;
            _recipeMarketSection.IsVisible = !_isChildMember;
            _newRecipeButton.IsVisible = _canReviewMeals;
            _shopping.IsVisible = _canReviewMeals;

            var plan = await _api.GetWeekAsync(_weekStart);
            var nominations = await _api.GetNominationsAsync(_weekStart);
            _planItems.Children.Clear();
            _nominationItems.Children.Clear();
            RenderNominations(nominations);
            foreach (var dayOffset in Enumerable.Range(0, 7))
            {
                var day = _weekStart.AddDays(dayOffset);
                var stack = new VerticalStackLayout { Spacing = 7 };
                var dayTitle = new Label { Text = day.ToString("dddd, MMMM d"), FontSize = 16, FontAttributes = FontAttributes.Bold };
                dayTitle.SetDynamicResource(VisualElement.StyleProperty, "TextBodyStrong");
                stack.Children.Add(dayTitle);
                if (_canReviewMeals)
                {
                    var dayShopping = new Button { Text = "🛒 Shopping list for this day", FontSize = 11, HorizontalOptions = LayoutOptions.Start };
                    dayShopping.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
                    dayShopping.Clicked += async (_, _) => await AddDayToShoppingAsync(day);
                    stack.Children.Add(dayShopping);
                }
                foreach (var slot in Slots)
                {
                    var slotDishes = plan.Entries
                        .Where(x => x.DayUtc.Date == day.Date && string.Equals(x.Slot, slot, StringComparison.OrdinalIgnoreCase))
                        .OrderBy(x => x.DishName)
                        .ToList();
                    var slotHeader = new Label
                    {
                        Text = slot,
                        FontSize = 13,
                        FontAttributes = FontAttributes.Bold,
                        Margin = new Thickness(0, 5, 0, 0)
                    };
                    slotHeader.SetDynamicResource(VisualElement.StyleProperty, "TextBodyStrong");
                    stack.Children.Add(slotHeader);

                    foreach (var dish in slotDishes)
                    {
                        if (_canReviewMeals)
                        {
                            var dishButton = new Button
                            {
                                Text = $"  •  {dish.DishName}   ·   Edit",
                                HorizontalOptions = LayoutOptions.Fill,
                                FontSize = 12
                            };
                            dishButton.SetDynamicResource(VisualElement.StyleProperty, "FoSecondaryButtonStyle");
                            dishButton.Clicked += async (_, _) => await EditMealAsync(day, slot, dish);
                            stack.Children.Add(dishButton);
                        }
                        else
                        {
                            var dishLabel = new Label { Text = $"•  {dish.DishName}", FontSize = 14, LineBreakMode = LineBreakMode.WordWrap };
                            dishLabel.SetDynamicResource(VisualElement.StyleProperty, "TextBody");
                            stack.Children.Add(dishLabel);
                        }
                    }

                    if (_canReviewMeals)
                    {
                        var addDish = new Button
                        {
                            Text = slotDishes.Count == 0 ? "＋ Add dish" : "＋ Add another dish",
                            HorizontalOptions = LayoutOptions.Start,
                            FontSize = 11
                        };
                        addDish.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
                        addDish.Clicked += async (_, _) => await EditMealAsync(day, slot, null);
                        stack.Children.Add(addDish);
                    }
                }
                stack.Padding = new Thickness(14);
                _planItems.Children.Add(Ui.ListCard(stack, "info"));
            }

            _status.Text = $"{plan.Entries.Count} planned dish{(plan.Entries.Count == 1 ? "" : "es")} this week";
        }
        catch (OperationCanceledException)
        {
            _status.Text = "The request timed out. Pull to refresh and try again.";
        }
        catch (FamilyApiException ex)
        {
            _status.Text = UserErrorMessage.From(ex);
        }
        catch (HttpRequestException)
        {
            _status.Text = "FamilyOS could not be reached. Check your connection and try again.";
        }
        catch (Exception)
        {
            _status.Text = "Something went wrong while loading meals.";
        }
        finally
        {
            _loading = false;
            SetBusy(false);
        }
    }


    private void RenderNominations(IReadOnlyList<MealNominationDto> nominations)
    {
        if (nominations.Count == 0)
        {
            var empty = new Label { Text = "No suggestions yet. Be the first to pick a family favorite!", FontSize = 13 };
            empty.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
            _nominationItems.Children.Add(empty);
            return;
        }

        foreach (var nomination in nominations)
        {
            var stack = new VerticalStackLayout { Spacing = 6 };
            var title = new Label { Text = nomination.Title, FontSize = 16, FontAttributes = FontAttributes.Bold };
            title.SetDynamicResource(VisualElement.StyleProperty, "TextBodyStrong");
            stack.Children.Add(title);
            if (!string.IsNullOrWhiteSpace(nomination.Note))
            {
                var note = new Label { Text = nomination.Note, FontSize = 12 };
                note.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
                stack.Children.Add(note);
            }
            var status = nomination.Status == "Open"
                ? _isChildMember ? "You can vote for this meal" : $"{nomination.VoteCount} vote{(nomination.VoteCount == 1 ? "" : "s")} · voting open"
                : nomination.Status == "Selected"
                    ? _isChildMember ? "This meal is on the plan" : $"✓ Added to plan{(nomination.PlannedDayUtc is DateTime day ? $" · {day:ddd}" : "")}"
                    : _isChildMember ? "Maybe another week" : "Not selected this week";
            var meta = new Label { Text = status, FontSize = 11 };
            meta.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
            stack.Children.Add(meta);

            if (nomination.Status == "Open")
            {
                var actions = new FlexLayout { Direction = FlexDirection.Row, Wrap = FlexWrap.Wrap, AlignItems = FlexAlignItems.Center };
                var vote = new Button
                {
                    Text = _isChildMember
                        ? nomination.HasVoted ? "♥ I like this" : "♡ I like this!"
                        : nomination.HasVoted ? "♥ Voted" : "♡ Vote",
                    FontSize = 12
                };
                vote.SetDynamicResource(VisualElement.StyleProperty, nomination.HasVoted ? "FoPrimaryButtonStyle" : "FoSecondaryButtonStyle");
                vote.Clicked += async (_, _) =>
                {
                    try { await _api.VoteForMealAsync(nomination.Id, nomination.HasVoted); await LoadAsync(); }
                    catch (Exception ex) { await DisplayAlertAsync("Vote not saved", ex is FamilyApiException ? UserErrorMessage.From(ex) : "Please try again.", "OK"); }
                };
                actions.Children.Add(vote);
                if (_canReviewMeals)
                {
                    var decide = new Button { Text = "Parent review", FontSize = 12, MinimumHeightRequest = 52 };
                    decide.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
                    decide.Clicked += async (_, _) => await ReviewNominationAsync(nomination);
                    actions.Children.Add(decide);
                }
                stack.Children.Add(actions);
            }
            _nominationItems.Children.Add(Ui.ListCard(stack, "violet"));
        }
    }

    private async Task NominateMealAsync(RecipeDto? recipe)
    {
        var title = recipe?.Name ?? await DisplayPromptAsync("Suggest a meal", "What should the family eat?", maxLength: 160);
        if (string.IsNullOrWhiteSpace(title)) return;
        var note = await DisplayPromptAsync("Add a note (optional)", "Anything the family should know?", maxLength: 300);
        try
        {
            await _api.NominateMealAsync(new NominateMealDto(title.Trim(), _weekStart, recipe?.Id,
                string.IsNullOrWhiteSpace(note) ? null : note.Trim()));
            await LoadAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Suggestion not added", ex is FamilyApiException ? UserErrorMessage.From(ex) : "Please try again.", "OK");
        }
    }

    private async Task ReviewNominationAsync(MealNominationDto nomination)
    {
        var choice = await DisplayActionSheetAsync("Parent decision", "Cancel", null, "Add to this week's plan", "Decline suggestion");
        if (choice == "Cancel" || string.IsNullOrWhiteSpace(choice)) return;
        try
        {
            if (choice == "Decline suggestion")
            {
                await _api.DecideNominationAsync(nomination.Id, new DecideMealNominationDto(false));
            }
            else
            {
                var dayNames = Enumerable.Range(0, 7).Select(i => _weekStart.AddDays(i).ToString("dddd")).ToArray();
                var dayName = await DisplayActionSheetAsync("Choose a day", "Cancel", null, dayNames);
                if (string.IsNullOrWhiteSpace(dayName) || dayName == "Cancel") return;
                var day = _weekStart.AddDays(Array.IndexOf(dayNames, dayName));
                var slot = await DisplayActionSheetAsync("Choose a meal", "Cancel", null, "Breakfast", "Lunch", "Dinner", "Snack");
                if (string.IsNullOrWhiteSpace(slot) || slot == "Cancel") return;
                await _api.DecideNominationAsync(nomination.Id,
                    new DecideMealNominationDto(true, DateTime.SpecifyKind(day.Date, DateTimeKind.Utc), slot));
            }
            await LoadAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Decision not saved", ex is FamilyApiException ? UserErrorMessage.From(ex) : "Only a parent can finalize a suggestion. Please try again.", "OK");
        }
    }

    private async Task EditMealAsync(DateTime day, string slot, MealEntryDto? existing)
    {
        if (existing is not null)
        {
            var action = await DisplayActionSheetAsync($"{day:dddd} · {slot}", "Cancel", "Remove meal", "Edit meal");
            if (action == "Remove meal")
            {
                if (!await DisplayAlertAsync("Remove meal", $"Remove {existing.DishName}?", "Remove", "Keep")) return;
                try
                {
                    await _api.RemoveEntryAsync(existing.Id);
                    await LoadAsync();
                }
                catch (Exception ex)
                {
                    await DisplayAlertAsync("Meal not removed", ex is FamilyApiException ? UserErrorMessage.From(ex) : "Could not remove this meal.", "OK");
                }
                return;
            }
            if (action != "Edit meal") return;
        }

        var dish = await DisplayPromptAsync(existing is null ? "Add meal" : "Edit meal",
            $"{day:dddd} · {slot}", initialValue: existing?.DishName ?? "", maxLength: 160);
        if (string.IsNullOrWhiteSpace(dish)) return;
        var ingredients = await DisplayPromptAsync("Ingredients", "Optional, comma-separated ingredients",
            initialValue: existing?.IngredientsCsv ?? "", maxLength: 1000);
        try
        {
            await _api.UpsertEntryAsync(new MealEntryWriteDto(
                DateTime.SpecifyKind(day.Date, DateTimeKind.Utc), slot, dish.Trim(),
                existing?.Notes, string.IsNullOrWhiteSpace(ingredients) ? null : ingredients.Trim(), _weekStart, existing?.RecipeId, existing?.Id));
            await LoadAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Meal not saved", ex is FamilyApiException ? UserErrorMessage.From(ex) : "Could not save this meal.", "OK");
        }
    }

    private async Task CreateRecipeAsync()
    {
        await Navigation.PushModalAsync(new NavigationPage(new RecipeEditorPage(_api)));
        await LoadAsync();
    }

    private void AddRecipeCard(RecipeDto recipe)
    {
        var stack = new VerticalStackLayout { Spacing = 6 };
        var title = new Label { Text = recipe.Name, FontSize = 16, FontAttributes = FontAttributes.Bold };
        title.SetDynamicResource(VisualElement.StyleProperty, "TextBodyStrong");
        if (Uri.TryCreate(recipe.ImageUrl, UriKind.Absolute, out var imageUri)
            && (imageUri.Scheme == Uri.UriSchemeHttps || imageUri.Scheme == Uri.UriSchemeHttp))
        {
            var image = new Image { Source = ImageSource.FromUri(imageUri), HeightRequest = 190, Aspect = Aspect.AspectFill };
            stack.Children.Add(image);
        }
        stack.Children.Add(title);
        var source = new Label { Text = recipe.IsBuiltIn ? "FAMILYOS RECIPE COLLECTION" : "YOUR FAMILY RECIPE", FontSize = 9, CharacterSpacing = 1.1 };
        source.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
        stack.Children.Add(source);
        if (recipe.Tags is { Count: > 0 })
        {
            var tags = new Label { Text = string.Join("  ·  ", recipe.Tags), FontSize = 11, LineBreakMode = LineBreakMode.WordWrap };
            tags.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
            stack.Children.Add(tags);
        }
        var ingredientPreview = recipe.IngredientNames is { Count: > 0 }
            ? string.Join(", ", recipe.IngredientNames.Take(5))
            : recipe.IngredientsCsv;
        var detail = new Label
        {
            Text = $"{recipe.Servings} servings" + (recipe.PrepMinutes is int prep ? $" · {prep} min prep" : "") + (recipe.CookMinutes is int cook ? $" · {cook} min cook" : "") + (string.IsNullOrWhiteSpace(recipe.Cuisine) ? "" : $" · {recipe.Cuisine}") + (string.IsNullOrWhiteSpace(ingredientPreview) ? "" : $"\n{ingredientPreview}"),
            FontSize = 13
        };
        detail.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
        stack.Children.Add(detail);
        if (!string.IsNullOrWhiteSpace(recipe.Description))
        {
            var description = new Label { Text = recipe.Description, FontSize = 13, LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 3 };
            description.SetDynamicResource(VisualElement.StyleProperty, "TextBody");
            stack.Children.Add(description);
        }
        var familyPreferences = _recipePreferences.Where(x => x.RecipeId == recipe.Id).ToList();
        var favoriteNames = familyPreferences.Where(x => x.IsFavorite).Select(x => x.MemberName).ToArray();
        var likedNames = familyPreferences.Where(x => x.Preference == "Like").Select(x => x.MemberName).ToArray();
        var dislikedNames = familyPreferences.Where(x => x.Preference == "Dislike").Select(x => x.MemberName).ToArray();
        var feedback = new List<string>();
        if (favoriteNames.Length > 0) feedback.Add($"♥ Favorites: {string.Join(", ", favoriteNames)}");
        if (likedNames.Length > 0) feedback.Add($"👍 Likes: {string.Join(", ", likedNames)}");
        if (dislikedNames.Length > 0) feedback.Add($"Not for: {string.Join(", ", dislikedNames)}");
        if (feedback.Count > 0)
        {
            var familySummary = new Label { Text = string.Join("   ·   ", feedback), FontSize = 11, LineBreakMode = LineBreakMode.WordWrap };
            familySummary.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
            stack.Children.Add(familySummary);
        }

        if (!string.IsNullOrWhiteSpace(recipe.Instructions))
        {
            var instructions = new Label { Text = recipe.Instructions, FontSize = 13 };
            instructions.SetDynamicResource(VisualElement.StyleProperty, "TextBody");
            stack.Children.Add(instructions);
        }

        var myPreference = familyPreferences.FirstOrDefault(x => x.IsCurrentMember);
        var feedbackActions = new FlexLayout { Direction = FlexDirection.Row, Wrap = FlexWrap.Wrap, AlignItems = FlexAlignItems.Center };
        var favorite = new Button { Text = myPreference?.IsFavorite == true ? "♥ Saved" : "♡ Favorite", FontSize = 11 };
        favorite.SetDynamicResource(VisualElement.StyleProperty, myPreference?.IsFavorite == true ? "FoPrimaryButtonStyle" : "FoGhostButtonStyle");
        favorite.Clicked += async (_, _) => await SaveRecipePreferenceAsync(recipe, myPreference?.Preference, !(myPreference?.IsFavorite ?? false));
        var like = new Button { Text = myPreference?.Preference == "Like" ? "✓ Liked" : "👍 Like", FontSize = 11 };
        like.SetDynamicResource(VisualElement.StyleProperty, myPreference?.Preference == "Like" ? "FoPrimaryButtonStyle" : "FoSecondaryButtonStyle");
        like.Clicked += async (_, _) => await SaveRecipePreferenceAsync(recipe, myPreference?.Preference == "Like" ? null : "Like", myPreference?.IsFavorite ?? false);
        var dislike = new Button { Text = myPreference?.Preference == "Dislike" ? "✓ Not for me" : "👎 Not for me", FontSize = 11 };
        dislike.SetDynamicResource(VisualElement.StyleProperty, myPreference?.Preference == "Dislike" ? "FoPrimaryButtonStyle" : "FoGhostButtonStyle");
        dislike.Clicked += async (_, _) => await SaveRecipePreferenceAsync(recipe, myPreference?.Preference == "Dislike" ? null : "Dislike", myPreference?.IsFavorite ?? false);
        feedbackActions.Children.Add(favorite);
        feedbackActions.Children.Add(like);
        feedbackActions.Children.Add(dislike);
        stack.Children.Add(feedbackActions);

        var actions = new FlexLayout { Direction = FlexDirection.Row, Wrap = FlexWrap.Wrap, AlignItems = FlexAlignItems.Center };
        var nominate = new Button { Text = "Nominate" , FontSize = 12 };
        nominate.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        nominate.Clicked += async (_, _) => await NominateMealAsync(recipe);
        actions.Children.Add(nominate);
        var apply = new Button { Text = "Add to plan", FontSize = 12 };
        apply.SetDynamicResource(VisualElement.StyleProperty, "FoSecondaryButtonStyle");
        apply.Clicked += async (_, _) => await ApplyRecipeAsync(recipe);
        var shop = new Button { Text = "Shopping list", FontSize = 12 };
        shop.SetDynamicResource(VisualElement.StyleProperty, "FoSecondaryButtonStyle");
        shop.Clicked += async (_, _) => await AddRecipeToShoppingAsync(recipe);
        if (_canReviewMeals)
        {
            actions.Children.Add(apply);
            actions.Children.Add(shop);
            if (!recipe.IsBuiltIn)
            {
                var delete = new Button { Text = "Delete", FontSize = 12 };
                delete.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
                delete.Clicked += async (_, _) => await DeleteRecipeAsync(recipe);
                actions.Children.Add(delete);
            }
        }
        stack.Children.Add(actions);
        _recipeItems.Children.Add(Ui.ListCard(stack, "muted"));
    }

    private void RenderRecipes()
    {
        _recipeItems.Children.Clear();
        var term = _recipeSearch.Text?.Trim() ?? string.Empty;
        var results = _allRecipes.Where(recipe =>
        {
            var textMatch = string.IsNullOrWhiteSpace(term)
                || recipe.Name.Contains(term, StringComparison.OrdinalIgnoreCase)
                || (recipe.IngredientsCsv?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false)
                || (recipe.IngredientNames?.Any(x => x.Contains(term, StringComparison.OrdinalIgnoreCase)) ?? false)
                || (recipe.Cuisine?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false)
                || (recipe.Description?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false)
                || (recipe.Tags?.Any(tag => tag.Contains(term, StringComparison.OrdinalIgnoreCase)) ?? false);
            var tagMatch = _activeRecipeFilter switch
            {
                "All" => true,
                "Favorites" => _recipePreferences.Any(x => x.RecipeId == recipe.Id && x.IsFavorite),
                _ => recipe.Tags?.Any(tag => string.Equals(tag, _activeRecipeFilter, StringComparison.OrdinalIgnoreCase)) ?? false
            };
            return textMatch && tagMatch;
        }).ToList();

        results = (_recipeSort.SelectedIndex switch
        {
            1 => results.OrderBy(x => (x.PrepMinutes ?? 999) + (x.CookMinutes ?? 999)).ThenBy(x => x.Name),
            2 => results.OrderBy(x => x.Name),
            _ => results.OrderByDescending(x => _recipePreferences.Count(p => p.RecipeId == x.Id && p.IsFavorite))
                .ThenByDescending(x => _recipePreferences.Count(p => p.RecipeId == x.Id && p.Preference == "Like"))
                .ThenByDescending(x => x.Tags?.Contains("Family-Favorite") == true)
                .ThenBy(x => x.Name)
        }).ToList();

        if (results.Count == 0)
        {
            AddInfo(_recipeItems, "No recipes found", "Try another search or choose a different category. Your search covers the full recipe collection.");
            _recipeLoadMore.IsVisible = _allRecipes.Count < _recipeTotalCount;
            _recipeLoadMore.Text = $"Load more recipes ({_recipeTotalCount - _allRecipes.Count} remaining)";
            return;
        }

        foreach (var recipe in results)
            AddRecipeCard(recipe);
        _recipeLoadMore.IsVisible = _allRecipes.Count < _recipeTotalCount;
        _recipeLoadMore.Text = $"Load more recipes ({_recipeTotalCount - _allRecipes.Count} remaining)";
    }

    private async Task SearchRecipesAsync(string? term)
    {
        _recipeSearchCts?.Cancel();
        _recipeSearchCts?.Dispose();
        _recipeSearchCts = new CancellationTokenSource();
        var token = _recipeSearchCts.Token;
        _activeRecipeSearchTerm = string.IsNullOrWhiteSpace(term) ? null : term.Trim();
        _activeRecipeTag = _activeRecipeFilter is "All" or "Favorites" ? null : _activeRecipeFilter;
        _activeRecipeFavoritesOnly = _activeRecipeFilter == "Favorites";
        _recipeLoadMore.IsEnabled = false;
        _recipeLoadMore.Text = "Searching recipes…";

        try
        {
            await Task.Delay(300, token);
            var page = await _api.GetRecipesPageAsync(0, RecipeBatchSize, token,
                _activeRecipeSearchTerm, _activeRecipeTag, _activeRecipeFavoritesOnly);
            var preferences = await _api.GetRecipePreferencesAsync(page.Items.Select(x => x.Id), token);
            if (token.IsCancellationRequested) return;
            _allRecipes = page.Items;
            _recipePreferences = preferences;
            _recipeTotalCount = page.TotalCount;
            RenderRecipes();
        }
        catch (OperationCanceledException) { }
        catch (FamilyApiException ex)
        {
            _status.Text = UserErrorMessage.From(ex);
        }
        catch (Exception)
        {
            _status.Text = "Recipe search is temporarily unavailable. Try again.";
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                _recipeLoadMore.IsEnabled = true;
                _recipeLoadMore.Text = $"Load more recipes ({Math.Max(0, _recipeTotalCount - _allRecipes.Count)} remaining)";
            }
        }
    }

    private async Task LoadMoreRecipesAsync()
    {
        if (_allRecipes.Count >= _recipeTotalCount || _loading) return;
        _recipeLoadMore.IsEnabled = false;
        var token = _recipeSearchCts?.Token ?? CancellationToken.None;
        var requestedSearch = _activeRecipeSearchTerm;
        var requestedTag = _activeRecipeTag;
        var requestedFavorites = _activeRecipeFavoritesOnly;
        _recipeLoadMore.Text = "Loading more recipes…";
        try
        {
            var page = await _api.GetRecipesPageAsync(_allRecipes.Count, RecipeBatchSize, token,
                requestedSearch, requestedTag, requestedFavorites);
            if (token.IsCancellationRequested || requestedSearch != _activeRecipeSearchTerm
                || requestedTag != _activeRecipeTag || requestedFavorites != _activeRecipeFavoritesOnly) return;
            var preferences = await _api.GetRecipePreferencesAsync(page.Items.Select(x => x.Id), token);
            _allRecipes.AddRange(page.Items);
            _recipePreferences.RemoveAll(x => page.Items.Any(item => item.Id == x.RecipeId));
            _recipePreferences.AddRange(preferences);
            _recipeTotalCount = page.TotalCount;
            RenderRecipes();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Recipes unavailable", ex is FamilyApiException ? UserErrorMessage.From(ex) : "Could not load more recipes. Please try again.", "OK");
        }
        finally
        {
            _recipeLoadMore.IsEnabled = true;
        }
    }

    private async Task SaveRecipePreferenceAsync(RecipeDto recipe, string? preference, bool isFavorite)
    {
        try
        {
            await _api.SetRecipePreferenceAsync(recipe.Id,
                new RecipeMemberPreferenceWriteDto(preference, isFavorite));
            await SearchRecipesAsync(_recipeSearch.Text);
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Preference not saved",
                ex is FamilyApiException ? UserErrorMessage.From(ex) : "Could not update this recipe. Please try again.", "OK");
        }
    }

    private async Task ApplyRecipeAsync(RecipeDto recipe)
    {
        var days = Enumerable.Range(0, 7).Select(i => _weekStart.AddDays(i)).ToArray();
        var dayChoices = days.Select(d => d.ToString("dddd, MMM d")).ToArray();
        var selectedDay = await DisplayActionSheetAsync($"Choose a day for {recipe.Name}", "Cancel", null, dayChoices);
        var dayIndex = Array.IndexOf(dayChoices, selectedDay);
        if (dayIndex < 0) return;
        var slot = await DisplayActionSheetAsync("Choose a meal", "Cancel", null, Slots);
        if (string.IsNullOrWhiteSpace(slot) || slot == "Cancel") return;
        try
        {
            await _api.ApplyRecipeAsync(recipe.Id, new ApplyRecipeDto(days[dayIndex], slot, _weekStart));
            await LoadAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Recipe not applied", ex is FamilyApiException ? UserErrorMessage.From(ex) : "Could not add the recipe.", "OK");
        }
    }

    private async Task AddRecipeToShoppingAsync(RecipeDto recipe)
    {
        var targetText = await DisplayPromptAsync("Shopping list", "Target servings (leave blank for recipe default)",
            initialValue: recipe.Servings.ToString(), maxLength: 3, keyboard: Keyboard.Numeric);
        if (targetText is null) return;
        int? target = int.TryParse(targetText, out var parsed) && parsed > 0 ? parsed : null;
        try
        {
            var result = await _api.AddRecipeToShoppingAsync(recipe.Id, target);
            await DisplayAlertAsync("Shopping list", ShoppingResultMessage.For(result.Added), "OK");
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Shopping list not updated", ex is FamilyApiException ? UserErrorMessage.From(ex) : "Could not add ingredients.", "OK");
        }
    }

    private async Task DeleteRecipeAsync(RecipeDto recipe)
    {
        if (!await DisplayAlertAsync("Delete recipe", $"Delete “{recipe.Name}”?", "Delete", "Keep")) return;
        try
        {
            await _api.DeleteRecipeAsync(recipe.Id);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Recipe not deleted", ex is FamilyApiException ? UserErrorMessage.From(ex) : "Could not delete this recipe.", "OK");
        }
    }

    private async Task AddDayToShoppingAsync(DateTime day)
    {
        try
        {
            var preview = await _api.GetShoppingPreviewAsync(_weekStart, day);
            if (preview.Items.Count == 0)
            {
                await DisplayAlertAsync("Daily shopping list", "There are no ingredients planned for this day.", "OK");
                return;
            }
            await Navigation.PushModalAsync(new NavigationPage(new ShoppingPreviewPage(_api, _weekStart, day, preview)));
            await LoadAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Shopping list unavailable", ex is FamilyApiException ? UserErrorMessage.From(ex) : "Could not create this day's list.", "OK");
        }
    }

    private async Task AddWeekToShoppingAsync()
    {
        try
        {
            var preview = await _api.GetShoppingPreviewAsync(_weekStart);
            if (preview.Items.Count == 0)
            {
                await DisplayAlertAsync("Weekly shopping list", "There are no ingredients planned for this week.", "OK");
                return;
            }
            await Navigation.PushModalAsync(new NavigationPage(new ShoppingPreviewPage(_api, _weekStart, null, preview)));
            await LoadAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Shopping list unavailable", ex is FamilyApiException ? UserErrorMessage.From(ex) : "Could not create this week's list.", "OK");
        }
    }

    private static DateTime MealMonday(DateTime value)
    {
        var day = DateTime.SpecifyKind(value.Date, DateTimeKind.Utc);
        var offset = day.DayOfWeek == DayOfWeek.Sunday ? 6 : (int)day.DayOfWeek - 1;
        return day.AddDays(-offset);
    }

    private string WeekLabel() => $"{_weekStart:MMM d} – {_weekStart.AddDays(6):MMM d, yyyy}";

    private void SetBusy(bool busy)
    {
        _previous.IsEnabled = !busy;
        _next.IsEnabled = !busy;
        _today.IsEnabled = !busy;
        _shopping.IsEnabled = !busy;
    }

    private static void AddInfo(VerticalStackLayout target, string title, string detail)
    {
        target.Children.Add(Ui.Empty(title, detail));
    }
}
