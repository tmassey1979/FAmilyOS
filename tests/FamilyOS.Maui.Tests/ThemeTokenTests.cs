using System.Xml.Linq;
using Xunit;

namespace FamilyOS.Maui.Tests;

/// <summary>
/// Validates design-token contract without requiring a MAUI device host.
/// FamilyOS palette (cool neutral layers, confident coral/teal accents and charcoal dark mode).
/// </summary>
public class ThemeTokenTests
{
    public static readonly IReadOnlyDictionary<string, string> AuroraDarkColors =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["bg"] = "#202831",
            ["surface"] = "#2B3540",
            ["surfaceAlt"] = "#303D48",
            ["border"] = "#485766",
            ["primary"] = "#FF927B",
            ["onAccent"] = "#202831",
            ["text"] = "#F5F7FA",
            ["textMuted"] = "#B7C2CC",
            ["danger"] = "#FF8798",
            ["success"] = "#69D5A0",
            ["warning"] = "#F5C46C",
        };

    public static readonly IReadOnlyDictionary<string, string> MauiDarkSemantic =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["BgPage"] = "#202831",
            ["BgSurface"] = "#2B3540",
            ["BgSurfaceAlt"] = "#303D48",
            ["BorderSubtle"] = "#485766",
            ["AccentPrimary"] = "#FF927B",
            ["TextOnAccent"] = "#202831",
            ["TextPrimary"] = "#F5F7FA",
            ["TextMuted"] = "#B7C2CC",
            ["AccentDanger"] = "#FF8798",
            ["AccentSuccess"] = "#69D5A0",
            ["AccentWarning"] = "#F5C46C",
        };

    public static readonly IReadOnlyList<string> RequiredSemanticKeys =
    [
        "BgPage", "BgSurface", "BgElevated", "BgSurfaceAlt", "BgInset", "BgGlow",
        "HeroSurface", "HeroText", "HeroAccent", "BorderSubtle",
        "TextPrimary", "TextMuted", "TextOnAccent",
        "AccentPrimary", "AccentDanger", "AccentSuccess", "AccentWarning",
        "AccentPrimarySoft", "AccentSecondarySoft", "AccentSunshineSoft", "AccentSkySoft", "AccentDangerSoft",
        "OverlayScrim"
    ];

    public static readonly IReadOnlyList<string> RequiredSpacingKeys =
    [
        "SpaceXs", "SpaceSm", "SpaceMd", "SpaceLg", "SpaceXl",
        "ControlHeightMin", "RadiusMd", "RadiusLg"
    ];

    [Fact]
    public void Aurora_dark_palette_maps_1_to_1_onto_maui_dark_semantics()
    {
        Assert.Equal(AuroraDarkColors["bg"], MauiDarkSemantic["BgPage"]);
        Assert.Equal(AuroraDarkColors["surface"], MauiDarkSemantic["BgSurface"]);
        Assert.Equal(AuroraDarkColors["surfaceAlt"], MauiDarkSemantic["BgSurfaceAlt"]);
        Assert.Equal(AuroraDarkColors["border"], MauiDarkSemantic["BorderSubtle"]);
        Assert.Equal(AuroraDarkColors["primary"], MauiDarkSemantic["AccentPrimary"]);
        Assert.Equal(AuroraDarkColors["onAccent"], MauiDarkSemantic["TextOnAccent"]);
        Assert.Equal(AuroraDarkColors["text"], MauiDarkSemantic["TextPrimary"]);
        Assert.Equal(AuroraDarkColors["textMuted"], MauiDarkSemantic["TextMuted"]);
        Assert.Equal(AuroraDarkColors["danger"], MauiDarkSemantic["AccentDanger"]);
        Assert.Equal(AuroraDarkColors["success"], MauiDarkSemantic["AccentSuccess"]);
        Assert.Equal(AuroraDarkColors["warning"], MauiDarkSemantic["AccentWarning"]);
    }

    [Fact]
    public void Light_palette_uses_neutral_layers_and_confident_brand_colors()
    {
        var path = FindRepoFile("src/FamilyOS.Maui/Resources/Themes/LightTheme.xaml");
        var xaml = File.ReadAllText(path);
        Assert.Contains("x:Key=\"BgPage\">#F8FAFF", xaml, StringComparison.Ordinal);
        Assert.Contains("x:Key=\"BgSurface\">#FFFFFF", xaml, StringComparison.Ordinal);
        Assert.Contains("x:Key=\"BgInset\">#E6EDFF", xaml, StringComparison.Ordinal);
        Assert.Contains("x:Key=\"HeroSurface\">#2848C7", xaml, StringComparison.Ordinal);
        Assert.Contains("x:Key=\"AccentPrimary\">#2C57FF", xaml, StringComparison.Ordinal);
        Assert.Contains("x:Key=\"AccentSecondary\">#00796E", xaml, StringComparison.Ordinal);
        Assert.Contains("x:Key=\"BgGlow\">#FFF0D1", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void App_starts_with_the_light_theme_dictionary()
    {
        var path = FindRepoFile("src/FamilyOS.Maui/App.xaml");
        var xaml = File.ReadAllText(path);
        Assert.Contains("Resources/Themes/LightTheme.xaml", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Resources/Themes/DarkTheme.xaml", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void Page_background_tracks_the_active_runtime_theme_resource()
    {
        var path = FindRepoFile("src/FamilyOS.Maui/Resources/Styles/Styles.xaml");
        var xaml = File.ReadAllText(path);
        Assert.Contains("Value=\"{DynamicResource BgPage}\"", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void Runtime_light_palette_matches_the_original_light_canvas()
    {
        var path = FindRepoFile("src/FamilyOS.Maui/Services/ThemeService.cs");
        var source = File.ReadAllText(path);
        Assert.Contains("[\"BgPage\"] = Color.FromArgb(\"#F8FAFF\")", source, StringComparison.Ordinal);
        Assert.Contains("[\"BgSurface\"] = Color.FromArgb(\"#FFFFFF\")", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Palette_resource_keys_are_unique()
    {
        var path = FindRepoFile("src/FamilyOS.Maui/Resources/Styles/Colors.xaml");
        var document = XDocument.Load(path);
        XNamespace x = "http://schemas.microsoft.com/winfx/2009/xaml";
        var keys = document.Descendants()
            .Attributes(x + "Key")
            .Select(attribute => attribute.Value)
            .ToArray();

        Assert.Equal(keys.Length, keys.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Dark_theme_xaml_declares_all_semantic_keys()
    {
        var path = FindRepoFile("src/FamilyOS.Maui/Resources/Themes/DarkTheme.xaml");
        var xaml = File.ReadAllText(path);
        foreach (var key in RequiredSemanticKeys)
            Assert.Contains($"x:Key=\"{key}\"", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void Light_theme_xaml_declares_all_semantic_keys()
    {
        var path = FindRepoFile("src/FamilyOS.Maui/Resources/Themes/LightTheme.xaml");
        var xaml = File.ReadAllText(path);
        foreach (var key in RequiredSemanticKeys)
            Assert.Contains($"x:Key=\"{key}\"", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void Spacing_dictionary_declares_core_scale()
    {
        var path = FindRepoFile("src/FamilyOS.Maui/Resources/Styles/Spacing.xaml");
        var xaml = File.ReadAllText(path);
        foreach (var key in RequiredSpacingKeys)
            Assert.Contains($"x:Key=\"{key}\"", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void Shared_controls_exist_on_disk()
    {
        string[] controls =
        [
            "FoButton", "FoCard", "FoBadge", "FoSectionTitle", "FoEmptyState",
            "FoStatusBanner", "FoListRow", "FoTextField", "FoLoadingView", "FoErrorView",
            "FoChip", "FoAvatar",
            "FoAppBar", "FoDialog", "FoSheet"
        ];
        foreach (var name in controls)
        {
            var path = FindRepoFile($"src/FamilyOS.Maui/Controls/{name}.xaml");
            Assert.True(File.Exists(path), $"Missing control {name}");
        }
    }

    [Fact]
    public void Design_system_docs_exist()
    {
        string[] docs =
        [
            "docs/design-system/README.md",
            "docs/design-system/PRINCIPLES.md",
            "docs/design-system/TOKENS.md",
            "docs/design-system/COMPONENTS.md",
            "docs/design-system/EXPO_MAPPING.md",
            "docs/design-system/ADDING_A_SCREEN.md",
            "docs/design-system/AGE_EXPERIENCE_GUIDELINES.md"
        ];
        foreach (var rel in docs)
            Assert.True(File.Exists(FindRepoFile(rel)), $"Missing {rel}");
    }

    [Fact]
    public void Youth_dashboards_follow_age_appropriate_design_contract()
    {
        var path = FindRepoFile("src/FamilyOS.Maui/Pages/YouthExperiencePage.cs");
        var source = File.ReadAllText(path);

        Assert.Contains("new FoCard", source, StringComparison.Ordinal);
        Assert.Contains("MinimumHeightRequest = 52", source, StringComparison.Ordinal);
        Assert.Contains("SemanticProperties.SetDescription(card", source, StringComparison.Ordinal);
        Assert.Contains("FontSize = 14", source, StringComparison.Ordinal);
        Assert.Contains("CreateChildMascot()", source, StringComparison.Ordinal);
        Assert.Contains("CreateChildCategoryIllustration(kind)", source, StringComparison.Ordinal);
        Assert.Contains("AddChildAction(\"chores\"", source, StringComparison.Ordinal);
        Assert.Contains("AddChildAction(\"money\"", source, StringComparison.Ordinal);
        Assert.Contains("nameof(MyMoneyPage)", source, StringComparison.Ordinal);

        var moneyPage = File.ReadAllText(FindRepoFile("src/FamilyOS.Maui/Pages/MyMoneyPage.cs"));
        Assert.Contains("OwnerMemberId == member.Id", moneyPage, StringComparison.Ordinal);
        Assert.Contains("GetLedgerAsync", moneyPage, StringComparison.Ordinal);
        Assert.DoesNotContain("FundAsync", moneyPage, StringComparison.Ordinal);
        var teenSpendingGuard = moneyPage.IndexOf(
            "if (member.Role.Equals(\"Teen\"", StringComparison.Ordinal);
        var spendingAction = moneyPage.IndexOf("_financeApi.ExpenseAsync", StringComparison.Ordinal);
        Assert.True(teenSpendingGuard >= 0 && spendingAction > teenSpendingGuard,
            "Only the Teen experience may expose the personal spending action.");
        Assert.DoesNotContain("nameof(OutcomesPage)", source, StringComparison.Ordinal);

        var outcomesController = File.ReadAllText(FindRepoFile("src/FamilyOS.Api/Controllers/OutcomesController.cs"));
        Assert.Contains("Authorize(Policy = FamilyAuthPolicies.AdultOrOwner)", outcomesController, StringComparison.Ordinal);
        Assert.Contains("AddChildAction(\"requests\"", source, StringComparison.Ordinal);
        Assert.DoesNotContain("Color.FromArgb", source, StringComparison.Ordinal);
        Assert.DoesNotContain("Colors.White", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Child_mascot_is_a_friendly_theme_aware_character_not_a_dragon_emoji()
    {
        var source = File.ReadAllText(FindRepoFile("src/FamilyOS.Maui/Pages/YouthExperiencePage.cs"));
        Assert.Contains("A rounded, layered baby-dragon illustration", source, StringComparison.Ordinal);
        var guidelines = File.ReadAllText(FindRepoFile("docs/design-system/AGE_EXPERIENCE_GUIDELINES.md"));
        Assert.Contains("dark tribal or tattoo-like styling", guidelines, StringComparison.Ordinal);
        Assert.Contains("big friendly eyes", source, StringComparison.Ordinal);
        Assert.Contains("AccentSecondary", source, StringComparison.Ordinal);
        Assert.Contains("AccentSunshineSoft", source, StringComparison.Ordinal);
        Assert.DoesNotContain("🐉", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Youth_task_screens_use_age_appropriate_labels_and_hide_adult_creation_views()
    {
        var source = File.ReadAllText(FindRepoFile("src/FamilyOS.Maui/Pages/TasksPage.cs"));
        Assert.Contains("_createdByMe.IsVisible = canManageHouseholdTasks;", source, StringComparison.Ordinal);
        Assert.Contains("Past chores", source, StringComparison.Ordinal);
        Assert.Contains("Past responsibilities", source, StringComparison.Ordinal);
        Assert.Contains("Added by", source, StringComparison.Ordinal);
        Assert.Contains("For you", source, StringComparison.Ordinal);
        Assert.Contains("_showCreatedByMe = false;", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Youth_request_screens_use_child_friendly_status_and_action_copy()
    {
        var source = File.ReadAllText(FindRepoFile("src/FamilyOS.Maui/Pages/RequestsPage.cs"));
        Assert.Contains("Ask my family", source, StringComparison.Ordinal);
        Assert.Contains("Your family has a question", source, StringComparison.Ordinal);
        var labels = File.ReadAllText(FindRepoFile("src/FamilyOS.Maui/Services/RequestIdentityLabelPolicy.cs"));
        Assert.Contains("You asked", labels, StringComparison.Ordinal);
        Assert.Contains("What I asked for", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Requests_hide_creation_until_a_known_member_role_is_loaded()
    {
        var source = File.ReadAllText(FindRepoFile("src/FamilyOS.Maui/Pages/RequestsPage.cs"));
        Assert.Contains("_createButton.IsVisible = !_showHistory && IsKnownMemberRole && !_isToddlerMember;", source, StringComparison.Ordinal);
        Assert.Contains("currentMember?.ExperienceBand, \"Toddler\"", source, StringComparison.Ordinal);
        Assert.Contains("if (_loading || !IsKnownMemberRole || _isToddlerMember) return;", source, StringComparison.Ordinal);
        Assert.Contains("string.Equals(_currentRole, \"Owner\", StringComparison.OrdinalIgnoreCase)", source, StringComparison.Ordinal);
        Assert.Contains("string.Equals(_currentRole, \"Adult\", StringComparison.OrdinalIgnoreCase)", source, StringComparison.Ordinal);
        Assert.Contains("string.Equals(_currentRole, \"Teen\", StringComparison.OrdinalIgnoreCase)", source, StringComparison.Ordinal);
        Assert.Contains("string.Equals(_currentRole, \"Child\", StringComparison.OrdinalIgnoreCase)", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Toddler_experience_uses_parent_managed_recurring_routines_and_picture_only_requests()
    {
        var youth = File.ReadAllText(FindRepoFile("src/FamilyOS.Maui/Pages/YouthExperiencePage.cs"));
        Assert.Contains("task => task.IsRecurring && !IsFinished(task.Status)", youth, StringComparison.Ordinal);
        Assert.Contains("GetToddlerRoutinePicture", youth, StringComparison.Ordinal);
        Assert.DoesNotContain("AddToddlerRoutineCard(\"🪥\"", youth, StringComparison.Ordinal);

        var requests = File.ReadAllText(FindRepoFile("src/FamilyOS.Maui/Pages/RequestsPage.cs"));
        Assert.Contains("AddToddlerPresetChoices();", requests, StringComparison.Ordinal);
        Assert.Contains("SubmitToddlerPresetAsync", requests, StringComparison.Ordinal);
        Assert.Contains("I need the potty", requests, StringComparison.Ordinal);
        Assert.Contains("if (_loading || !IsKnownMemberRole || _isToddlerMember) return;", requests, StringComparison.Ordinal);

        var application = File.ReadAllText(FindRepoFile("src/FamilyOS.Application/Requests/RequestCommands.cs"));
        Assert.Contains("ToddlerRequestPresetPolicy.IsAllowed(type, title, answers)", application, StringComparison.Ordinal);
        Assert.Contains("EnsureToddlerRequestIsPresetAsync(request.Type, request.Title, request.GetAnswers(), ct)", application, StringComparison.Ordinal);
    }

    [Fact]
    public void Toddler_potty_chart_records_positive_attempts_without_penalties()
    {
        var page = File.ReadAllText(FindRepoFile("src/FamilyOS.Maui/Pages/YouthExperiencePage.cs"));
        Assert.Contains("AddToddlerPottyChart(pottyChart, currentMemberId)", page, StringComparison.Ordinal);
        Assert.Contains("Every try counts.", page, StringComparison.Ordinal);
        Assert.Contains("RecordToddlerPottyAttemptAsync(memberId, \"Tried\")", page, StringComparison.Ordinal);
        Assert.Contains("RecordToddlerPottyAttemptAsync(memberId, \"UsedPotty\")", page, StringComparison.Ordinal);
        Assert.DoesNotContain("accident", page, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("punishment", page, StringComparison.OrdinalIgnoreCase);

        var api = File.ReadAllText(FindRepoFile("src/FamilyOS.Api/Controllers/ToddlerRoutinesController.cs"));
        Assert.Contains("AgeBasedExperiencePolicy.GetExperienceBand", api, StringComparison.Ordinal);
        Assert.Contains("ToddlerChartAccessPolicy.CanAccess(currentRole, currentMemberId, target.Id)", api, StringComparison.Ordinal);
        var family = File.ReadAllText(FindRepoFile("src/FamilyOS.Maui/Pages/FamilyPage.cs"));
        Assert.Contains("View potty chart", family, StringComparison.Ordinal);
        Assert.Contains("GetPottyChartAsync(member.Id)", family, StringComparison.Ordinal);
    }

    [Fact]
    public void Child_meal_experience_is_a_simple_read_only_plan_with_voting()
    {
        var source = File.ReadAllText(FindRepoFile("src/FamilyOS.Maui/Pages/MealsPage.cs"));
        Assert.Contains("_recipeMarketSection.IsVisible = !_isChildMember;", source, StringComparison.Ordinal);
        Assert.Contains("_shopping.IsVisible = _canReviewMeals;", source, StringComparison.Ordinal);
        Assert.Contains("if (_canReviewMeals)", source, StringComparison.Ordinal);
        Assert.Contains("Suggest a meal", source, StringComparison.Ordinal);
        Assert.Contains("Everyone can suggest and vote. Adults make the final plan.", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Child_meal_votes_use_simple_encouraging_language()
    {
        var source = File.ReadAllText(FindRepoFile("src/FamilyOS.Maui/Pages/MealsPage.cs"));
        Assert.Contains("_isChildMember ? \"You can vote for this meal\"", source, StringComparison.Ordinal);
        Assert.Contains("_isChildMember ? \"This meal is on the plan\"", source, StringComparison.Ordinal);
        Assert.Contains("_isChildMember ? \"Maybe another week\"", source, StringComparison.Ordinal);
        Assert.Contains("\"♡ I like this!\"", source, StringComparison.Ordinal);
        Assert.Contains("\"♥ I like this\"", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Youth_calendar_uses_personal_task_links_and_role_specific_copy()
    {
        var source = File.ReadAllText(FindRepoFile("src/FamilyOS.Maui/Pages/CalendarPage.cs"));
        Assert.Contains("List<FamilyTaskDto> tasks = IsAdultMember", source, StringComparison.Ordinal);
        Assert.Contains("IsChildMember ? \"My week\"", source, StringComparison.Ordinal);
        Assert.Contains("IsTeenMember ? \"My calendar\"", source, StringComparison.Ordinal);
        Assert.Contains("_add.IsVisible = IsKnownRole;", source, StringComparison.Ordinal);
        Assert.Contains("IsChildMember ? \"Chore\"", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Meal_management_controls_start_hidden_until_role_is_known()
    {
        var source = File.ReadAllText(FindRepoFile("src/FamilyOS.Maui/Pages/MealsPage.cs"));
        Assert.Contains("_isChildMember = true;", source, StringComparison.Ordinal);
        Assert.Contains("_recipeMarketSection.IsVisible = false;", source, StringComparison.Ordinal);
        Assert.Contains("_newRecipeButton.IsVisible = false;", source, StringComparison.Ordinal);
        Assert.Contains("_shopping.IsVisible = false;", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Child_dashboard_previews_translate_request_and_meal_statuses_into_simple_language()
    {
        var source = File.ReadAllText(FindRepoFile("src/FamilyOS.Maui/Pages/YouthExperiencePage.cs"));
        Assert.Contains("childFriendly: true", source, StringComparison.Ordinal);
        Assert.Contains("You can vote for this meal", source, StringComparison.Ordinal);
        Assert.Contains("Waiting for your family", source, StringComparison.Ordinal);
        Assert.Contains("Approved with a few steps", source, StringComparison.Ordinal);
        Assert.Contains("You asked", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Calendar_hides_create_actions_and_task_details_for_unknown_roles()
    {
        var source = File.ReadAllText(FindRepoFile("src/FamilyOS.Maui/Pages/CalendarPage.cs"));
        Assert.Contains("_add.IsVisible = IsKnownRole;", source, StringComparison.Ordinal);
        Assert.Contains("List<FamilyTaskDto> tasks = IsAdultMember", source, StringComparison.Ordinal);
        Assert.Contains(": IsYouthMember ? await _tasks.GetMyTasksAsync() : new List<FamilyTaskDto>();", source, StringComparison.Ordinal);
        Assert.Contains("if (!IsKnownRole) return;", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Button_styles_are_declared()
    {
        var path = FindRepoFile("src/FamilyOS.Maui/Resources/Styles/Styles.xaml");
        var xaml = File.ReadAllText(path);
        foreach (var key in new[] { "FoPrimaryButtonStyle", "FoSecondaryButtonStyle", "FoDangerButtonStyle", "FoGhostButtonStyle", "FoAccentButtonStyle", "FoCardFrameStyle", "FoCardAccentFrameStyle" })
            Assert.Contains($"x:Key=\"{key}\"", xaml, StringComparison.Ordinal);
    }


    [Fact]
    public void Rounded_font_is_applied_to_text_controls_not_content_pages()
    {
        var path = FindRepoFile("src/FamilyOS.Maui/Resources/Styles/Styles.xaml");
        var document = XDocument.Load(path);
        XNamespace maui = "http://schemas.microsoft.com/dotnet/2021/maui";

        var pageStyle = document.Descendants(maui + "Style")
            .Single(style => (string?)style.Attribute("TargetType") == "ContentPage");
        Assert.DoesNotContain(pageStyle.Elements(maui + "Setter"),
            setter => (string?)setter.Attribute("Property") == "FontFamily");

        var labelStyle = document.Descendants(maui + "Style")
            .Single(style => (string?)style.Attribute("TargetType") == "Label");
        Assert.Contains(labelStyle.Elements(maui + "Setter"),
            setter => (string?)setter.Attribute("Property") == "FontFamily" &&
                      (string?)setter.Attribute("Value") == "sans-serif-rounded");
    }


    [Fact]
    public void Shared_typography_applies_rounded_font_to_text_and_date_time_controls()
    {
        var path = FindRepoFile("src/FamilyOS.Maui/Resources/Styles/Styles.xaml");
        var document = XDocument.Load(path);
        XNamespace maui = "http://schemas.microsoft.com/dotnet/2021/maui";

        foreach (var targetType in new[] { "Label", "Button", "Entry", "Editor", "SearchBar", "Picker", "DatePicker", "TimePicker" })
        {
            var style = document.Descendants(maui + "Style")
                .FirstOrDefault(candidate => (string?)candidate.Attribute("TargetType") == targetType);
            Assert.NotNull(style);
            Assert.Contains(style!.Elements(maui + "Setter"),
                setter => (string?)setter.Attribute("Property") == "FontFamily" &&
                          (string?)setter.Attribute("Value") == "sans-serif-rounded");
        }
    }

    [Fact]
    public void Task_due_dates_use_native_date_picker_instead_of_typed_date_prompts()
    {
        var createPath = FindRepoFile("src/FamilyOS.Maui/Pages/TasksPage.Create.cs");
        var assignPath = FindRepoFile("src/FamilyOS.Maui/Pages/TasksPage.cs");
        var createSource = File.ReadAllText(createPath);
        var assignSource = File.ReadAllText(assignPath);

        Assert.Contains("new DatePicker", createSource, StringComparison.Ordinal);
        Assert.Contains("PickTaskDueDateAsync", createSource, StringComparison.Ordinal);
        Assert.DoesNotContain("Due date (yyyy-MM-dd)", createSource, StringComparison.Ordinal);
        Assert.Contains("PickTaskDueDateAsync", assignSource, StringComparison.Ordinal);
        Assert.DoesNotContain("Enter one as YYYY-MM-DD", assignSource, StringComparison.Ordinal);
    }


    [Fact]
    public void Maui_launcher_icon_uses_a_single_foreground_mark_on_a_plain_background()
    {
        var generator = File.ReadAllText(FindRepoFile("scripts/expand-maui-graphics.py"));

        Assert.Contains("Image.new(\"RGB\", (1024, 1024), NAVY[:3]).save(appicon_dir / \"appicon.png\"", generator, StringComparison.Ordinal);
        Assert.Contains("foreground_path = find_src(", generator, StringComparison.Ordinal);
        Assert.Contains("\"mobile/assets/adaptive-icon.png\"", generator, StringComparison.Ordinal);
        Assert.Contains("fit_logo(foreground, 1024, 0.72, (0, 0, 0, 0))", generator, StringComparison.Ordinal);
        Assert.DoesNotContain("fit_logo(icon, 1024, 0.92, NAVY)", generator, StringComparison.Ordinal);
    }

    [Fact]
    public void Shell_header_uses_wordmark_only_without_repeating_the_app_mark()
    {
        var generator = File.ReadAllText(FindRepoFile("scripts/expand-maui-graphics.py"));

        Assert.Contains("header_src = word_navy or word_black", generator, StringComparison.Ordinal);
        Assert.Contains("Header wordmark", generator, StringComparison.Ordinal);
        Assert.DoesNotContain("src = lockup or word_navy or word_black", generator, StringComparison.Ordinal);
    }

    [Fact]
    public void Location_tracking_notification_uses_the_FamilyOs_notification_glyph()
    {
        var service = File.ReadAllText(FindRepoFile("src/FamilyOS.Maui/Platforms/Android/LocationTrackingForegroundService.cs"));

        Assert.Contains("SetSmallIcon(global::FamilyOS.Maui.Resource.Drawable.familyos_notification)", service, StringComparison.Ordinal);
        Assert.DoesNotContain("Android.Resource.Drawable.IcMenuMyLocation", service, StringComparison.Ordinal);
    }

    [Fact]
    public void Android_launcher_uses_explicit_FamilyOs_adaptive_and_legacy_resources()
    {
        var manifest = XDocument.Load(FindRepoFile("src/FamilyOS.Maui/Platforms/Android/AndroidManifest.xml"));
        XNamespace android = "http://schemas.android.com/apk/res/android";
        var application = manifest.Descendants("application").Single();

        Assert.Equal("@mipmap/familyos_launcher", (string?)application.Attribute(android + "icon"));
        Assert.Equal("@mipmap/familyos_launcher", (string?)application.Attribute(android + "roundIcon"));

        var stagingScript = File.ReadAllText(FindRepoFile("scripts/stage-maui-brand-assets.sh"));
        Assert.Contains("mipmap-anydpi-v26", stagingScript, StringComparison.Ordinal);
        Assert.Contains("familyos_launcher_foreground.png", stagingScript, StringComparison.Ordinal);
        Assert.Contains("mipmap-xxxhdpi/familyos_launcher.png", stagingScript, StringComparison.Ordinal);
        Assert.Contains("familyos_launcher_background", stagingScript, StringComparison.Ordinal);
        Assert.Contains("Validated FamilyOS adaptive and legacy Android launcher resources.", stagingScript, StringComparison.Ordinal);
    }

    [Fact]
    public void Firebase_notifications_use_the_generated_FamilyOs_monochrome_icon()
    {
        var manifest = XDocument.Load(FindRepoFile("src/FamilyOS.Maui/Platforms/Android/AndroidManifest.xml"));
        XNamespace android = "http://schemas.android.com/apk/res/android";
        var metadata = manifest.Descendants("meta-data").FirstOrDefault(element =>
            (string?)element.Attribute(android + "name") == "com.google.firebase.messaging.default_notification_icon");

        Assert.NotNull(metadata);
        Assert.Equal("@drawable/familyos_notification", (string?)metadata!.Attribute(android + "resource"));

        var notificationDrawable = FindRepoFile("src/FamilyOS.Maui/Platforms/Android/Resources/drawable/familyos_notification.xml");
        Assert.True(File.Exists(notificationDrawable));
        var drawable = XDocument.Load(notificationDrawable);
        Assert.Equal("vector", drawable.Root?.Name.LocalName);
        Assert.Contains(drawable.Descendants(), element =>
            element.Name.LocalName == "path" &&
            (string?)element.Attribute(XName.Get("fillColor", "http://schemas.android.com/apk/res/android")) == "#FFFFFFFF");
    }

    [Fact]
    public void Task_views_separate_assigned_created_and_historical_work()
    {
        var page = File.ReadAllText(FindRepoFile("src/FamilyOS.Maui/Pages/TasksPage.cs"));
        var apiClient = File.ReadAllText(FindRepoFile("src/FamilyOS.Maui/Services/TasksApiClient.cs"));
        var apiController = File.ReadAllText(FindRepoFile("src/FamilyOS.Api/Controllers/TasksController.cs"));
        var queryHandlers = File.ReadAllText(FindRepoFile("src/FamilyOS.Application/Tasks/TaskCommands.Handlers.Part2.cs"));
        var commands = File.ReadAllText(FindRepoFile("src/FamilyOS.Application/Tasks/TaskCommands.cs"));

        Assert.Contains("GetCreatedByMeTasksAsync", apiClient, StringComparison.Ordinal);
        Assert.Contains("api/tasks/created-by-me", apiClient, StringComparison.Ordinal);
        Assert.Contains("[HttpGet(\"created-by-me\")]", apiController, StringComparison.Ordinal);
        Assert.Contains("GetCreatedByMeTasksQuery", commands, StringComparison.Ordinal);
        Assert.Contains("t.CreatedByMemberId == _current.MemberId", queryHandlers, StringComparison.Ordinal);
        Assert.Contains("CreatedByName", commands, StringComparison.Ordinal);
        Assert.Contains("CreatedByName", apiClient, StringComparison.Ordinal);
        Assert.Contains("GetHistoryTasksAsync", page, StringComparison.Ordinal);
        Assert.Contains("IsHistoryStatus", page, StringComparison.Ordinal);
        Assert.Contains("Created by {task.CreatedByName}", page, StringComparison.Ordinal);
        Assert.Contains("Assigned to {task.AssignedToName}", page, StringComparison.Ordinal);
        Assert.Contains("_canManageHouseholdTasks", page, StringComparison.Ordinal);
        Assert.Contains("task.AssignedToMemberId == _currentMemberId", page, StringComparison.Ordinal);
        Assert.Contains("new[] { \"History\" }", page, StringComparison.Ordinal);
        Assert.DoesNotContain("_isYouthMember", page, StringComparison.Ordinal);
        Assert.Contains("Only Adults/Owners can view household-wide tasks.", queryHandlers, StringComparison.Ordinal);
        var recurrenceHandlers = File.ReadAllText(FindRepoFile("src/FamilyOS.Application/Tasks/TaskCommands.Handlers.Part1.cs"));
        Assert.Contains("Only Adults/Owners can view household recurring routines.", recurrenceHandlers, StringComparison.Ordinal);
        Assert.Contains("EnsureCanViewTask(task)", queryHandlers, StringComparison.Ordinal);
        Assert.Contains("task.CreatedByMemberId != _current.MemberId", queryHandlers, StringComparison.Ordinal);
    }

    [Fact]
    public void Youth_home_previews_hide_terminal_tasks_and_requests()
    {
        var page = File.ReadAllText(FindRepoFile("src/FamilyOS.Maui/Pages/YouthExperiencePage.cs"));

        Assert.Contains("tasks.Where(task => !IsFinished(task.Status) && (!excludeRecurring || !task.IsRecurring))", page, StringComparison.Ordinal);
        Assert.Contains("requests", page, StringComparison.Ordinal);
        Assert.Contains(".Where(request => !IsFinishedRequest(request.Status))", page, StringComparison.Ordinal);
        Assert.Contains("IsFinishedRequest(string status)", page, StringComparison.Ordinal);
        Assert.Contains("|| status.Equals(\"Declined\"", page, StringComparison.Ordinal);
        Assert.Contains("Created by {task.CreatedByName}", page, StringComparison.Ordinal);
        Assert.Contains("Assigned to {task.AssignedToName}", page, StringComparison.Ordinal);
        Assert.Contains("Created by you", page, StringComparison.Ordinal);
        Assert.Contains("currentMemberId, childFriendly:", page, StringComparison.Ordinal);
    }

    [Fact]
    public void Child_dashboard_uses_a_dragon_and_youth_cards_constrain_content_to_phone_width()
    {
        var page = File.ReadAllText(FindRepoFile("src/FamilyOS.Maui/Pages/YouthExperiencePage.cs"));

        Assert.Contains("A rounded, layered baby-dragon illustration", page, StringComparison.Ordinal);
        Assert.Contains("big friendly eyes", page, StringComparison.Ordinal);
        Assert.Contains("new Thickness(16, 16, 16, 24)", page, StringComparison.Ordinal);
        Assert.Contains("Orientation = ScrollOrientation.Vertical", page, StringComparison.Ordinal);
        Assert.Contains("new ColumnDefinition(GridLength.Star)", page, StringComparison.Ordinal);
        Assert.Contains("HorizontalOptions = LayoutOptions.Fill", page, StringComparison.Ordinal);
        Assert.DoesNotContain("A friendly little FamilyOS helper character", page, StringComparison.Ordinal);
        Assert.DoesNotContain("MascotEye()", page, StringComparison.Ordinal);
    }

    [Fact]
    public void Calendar_and_meal_planner_controls_fit_narrow_phone_screens()
    {
        var calendar = File.ReadAllText(FindRepoFile("src/FamilyOS.Maui/Pages/CalendarPage.cs"));
        var meals = File.ReadAllText(FindRepoFile("src/FamilyOS.Maui/Pages/MealsPage.cs"));

        Assert.Contains("WidthRequest = 48", calendar, StringComparison.Ordinal);
        Assert.Contains("Previous 14 days", calendar, StringComparison.Ordinal);
        Assert.Contains("Orientation = ScrollOrientation.Vertical", calendar, StringComparison.Ordinal);
        Assert.Contains("LineBreakMode = LineBreakMode.WordWrap", calendar, StringComparison.Ordinal);

        Assert.Contains("WidthRequest = 48", meals, StringComparison.Ordinal);
        Assert.Contains("Previous week", meals, StringComparison.Ordinal);
        Assert.Contains("Orientation = ScrollOrientation.Vertical", meals, StringComparison.Ordinal);
        Assert.Contains("HorizontalOptions = LayoutOptions.Fill", meals, StringComparison.Ordinal);
    }

    [Fact]
    public void Calendar_hides_event_mutations_from_child_members()
    {
        var page = File.ReadAllText(FindRepoFile("src/FamilyOS.Maui/Pages/CalendarPage.cs"));

        Assert.Contains("FamilyApiClient family", page, StringComparison.Ordinal);
        Assert.Contains("string.Equals(role, \"Owner\", StringComparison.OrdinalIgnoreCase)", page, StringComparison.Ordinal);
        Assert.Contains("string.Equals(role, \"Adult\", StringComparison.OrdinalIgnoreCase)", page, StringComparison.Ordinal);
        Assert.DoesNotContain("|| string.Equals(role, \"Teen\", StringComparison.OrdinalIgnoreCase)", page, StringComparison.Ordinal);
        Assert.Contains("if (_canManageEvents && !item.IsSystemGenerated)", page, StringComparison.Ordinal);
        Assert.Contains("FamilyOS birthday", page, StringComparison.Ordinal);
        Assert.Contains("Children cannot edit calendar events.", File.ReadAllText(FindRepoFile("src/FamilyOS.Application/Calendar/CalendarCommands.cs")), StringComparison.Ordinal);
        Assert.Contains("Children cannot cancel calendar events.", File.ReadAllText(FindRepoFile("src/FamilyOS.Application/Calendar/CalendarCommands.cs")), StringComparison.Ordinal);
        Assert.Contains("FamilyOS-generated birthday events cannot be edited.", File.ReadAllText(FindRepoFile("src/FamilyOS.Application/Calendar/CalendarCommands.cs")), StringComparison.Ordinal);
        Assert.Contains("FamilyOS-generated birthday events cannot be cancelled.", File.ReadAllText(FindRepoFile("src/FamilyOS.Application/Calendar/CalendarCommands.cs")), StringComparison.Ordinal);
    }

    [Fact]
    public void Meal_nomination_review_is_only_shown_to_household_adults()
    {
        var page = File.ReadAllText(FindRepoFile("src/FamilyOS.Maui/Pages/MealsPage.cs"));
        var controller = File.ReadAllText(FindRepoFile("src/FamilyOS.Api/Controllers/MealNominationsController.cs"));

        Assert.Contains("FamilyApiClient family", page, StringComparison.Ordinal);
        Assert.Contains("string.Equals(role, \"Owner\", StringComparison.OrdinalIgnoreCase)", page, StringComparison.Ordinal);
        Assert.Contains("string.Equals(role, \"Adult\", StringComparison.OrdinalIgnoreCase)", page, StringComparison.Ordinal);
        Assert.Contains("if (_canReviewMeals)", page, StringComparison.Ordinal);
        Assert.Contains("role is not (FamilyRole.Owner or FamilyRole.Adult)", controller, StringComparison.Ordinal);
    }

    [Fact]
    public void Task_metadata_chips_wrap_instead_of_overflowing_the_phone_width()
    {
        var page = File.ReadAllText(FindRepoFile("src/FamilyOS.Maui/Pages/TasksPage.cs"));

        Assert.Contains("var tags = new FlexLayout", page, StringComparison.Ordinal);
        Assert.Contains("Wrap = FlexWrap.Wrap", page, StringComparison.Ordinal);
        Assert.Contains("var actions = new FlexLayout { Direction = FlexDirection.Row, Wrap = FlexWrap.Wrap", page, StringComparison.Ordinal);
        Assert.Contains("Created by {task.CreatedByName}", page, StringComparison.Ordinal);
        Assert.Contains("Assigned to {task.AssignedToName}", page, StringComparison.Ordinal);
    }

    [Fact]
    public void Request_views_keep_terminal_items_in_history_and_separate_review_from_outgoing()
    {
        var page = File.ReadAllText(FindRepoFile("src/FamilyOS.Maui/Pages/RequestsPage.cs"));
        var guidelines = File.ReadAllText(FindRepoFile("docs/design-system/AGE_EXPERIENCE_GUIDELINES.md"));

        Assert.Contains("IsHistoryStatus(request.Status)", page, StringComparison.Ordinal);
        Assert.Contains("RequestIdentityLabelPolicy.Describe(", page, StringComparison.Ordinal);
        Assert.Contains("GetIncomingAsync()", page, StringComparison.Ordinal);
        Assert.Contains("Incoming to me", page, StringComparison.Ordinal);
        Assert.Contains("Family review", page, StringComparison.Ordinal);
        Assert.Contains("canReviewFamilyRequests", page, StringComparison.Ordinal);
        Assert.Contains("string.Equals(_currentRole, \"Owner\"", page, StringComparison.Ordinal);
        Assert.Contains("string.Equals(_currentRole, \"Adult\"", page, StringComparison.Ordinal);
        Assert.Contains("request.RequesterMemberId != _currentMemberId", page, StringComparison.Ordinal);
        Assert.Contains("direct recipient support", guidelines, StringComparison.Ordinal);
        Assert.Contains("Screen-by-screen role intent", guidelines, StringComparison.Ordinal);
        Assert.Contains("| Tasks |", guidelines, StringComparison.Ordinal);
        Assert.Contains("| Requests |", guidelines, StringComparison.Ordinal);
        var apiClient = File.ReadAllText(FindRepoFile("src/FamilyOS.Maui/Services/RequestsApiClient.cs"));
        var apiController = File.ReadAllText(FindRepoFile("src/FamilyOS.Api/Controllers/RequestsController.cs"));
        var archiveHandler = File.ReadAllText(FindRepoFile("src/FamilyOS.Application/Requests/RequestCommands.cs"));
        Assert.Contains("GetHistoryListAsync", apiClient, StringComparison.Ordinal);
        Assert.Contains("api/requests/history", apiClient, StringComparison.Ordinal);
        Assert.Contains("[HttpGet(\"history\")]", apiController, StringComparison.Ordinal);
        Assert.Contains("GetRequestArchiveQuery", archiveHandler, StringComparison.Ordinal);
        Assert.Contains("FamilyRole.Owner or FamilyRole.Adult", archiveHandler, StringComparison.Ordinal);
        Assert.Contains("is not (FamilyRole.Owner or FamilyRole.Adult)", archiveHandler, StringComparison.Ordinal);
        Assert.Contains("request.RequesterMemberId == _current.MemberId", archiveHandler, StringComparison.Ordinal);
        Assert.Contains("request.RecipientMemberId == _current.MemberId", archiveHandler, StringComparison.Ordinal);
        Assert.Contains("api/requests/incoming", apiClient, StringComparison.Ordinal);
        Assert.Contains("[HttpGet(\"incoming\")]", apiController, StringComparison.Ordinal);
    }

    [Fact]
    public void Global_sign_out_is_available_at_the_bottom_of_settings_and_youth_navigation_uses_menu_icon()
    {
        var settings = File.ReadAllText(FindRepoFile("src/FamilyOS.Maui/Pages/SettingsPage.cs"));
        var app = File.ReadAllText(FindRepoFile("src/FamilyOS.Maui/App.xaml.cs"));
        var home = File.ReadAllText(FindRepoFile("src/FamilyOS.Maui/Services/FeatureCatalog.cs"));
        var youth = File.ReadAllText(FindRepoFile("src/FamilyOS.Maui/Pages/YouthExperiencePage.cs"));

        Assert.Contains("Children = { heading, _status, profileCard, appearanceCard, accountCard, _starRateCard, quietCard, _googleCard, notificationCard, pendingChangesCard, developerCard, resetCard, _signOut }", settings, StringComparison.Ordinal);
        Assert.Contains("await app.SignOutAsync()", settings, StringComparison.Ordinal);
        Assert.Contains("public async Task SignOutAsync()", app, StringComparison.Ordinal);
        Assert.Contains("_offlineStore.ClearScope()", app, StringComparison.Ordinal);
        Assert.Contains("SetSignOutRequired(true)", app, StringComparison.Ordinal);
        Assert.Contains("\"SettingsPage\", \"☰\"", home, StringComparison.Ordinal);
        Assert.Contains("\"☰\", \"Settings\"", youth, StringComparison.Ordinal);
        Assert.Contains("var isChild = string.Equals(me.Role, \"Child\", StringComparison.OrdinalIgnoreCase);", settings, StringComparison.Ordinal);
        Assert.Contains("_googleCard.IsVisible = !isChild;", settings, StringComparison.Ordinal);
        Assert.Contains("if (!isChild)", settings, StringComparison.Ordinal);
        Assert.Contains("google = await _me.GetGoogleCalendarStatusAsync();", settings, StringComparison.Ordinal);
        Assert.Contains("Signed in as {_profile.DisplayName}", settings, StringComparison.Ordinal);
        Assert.DoesNotContain("Member ID:", settings, StringComparison.Ordinal);

        var youthPage = File.ReadAllText(FindRepoFile("src/FamilyOS.Maui/Pages/YouthExperiencePage.cs"));
        Assert.DoesNotContain("AddChildAction(\"money\", \"My money\", balanceSummary, string.Empty)", youthPage, StringComparison.Ordinal);
        Assert.DoesNotContain("Budget & savings\", \"My money and activity\", string.Empty", youthPage, StringComparison.Ordinal);
    }

    [Fact]
    public void Toddler_routine_cards_offer_safe_next_actions_without_duplicate_chore_cards()
    {
        var page = File.ReadAllText(FindRepoFile("src/FamilyOS.Maui/Pages/YouthExperiencePage.cs"));

        Assert.Contains("GetToddlerRoutineAction(routine)", page, StringComparison.Ordinal);
        Assert.Contains("\"Assigned\" or \"Reassigned\" => (\"accept\",", page, StringComparison.Ordinal);
        Assert.Contains("\"Accepted\" or \"Deferred\" => (\"start\",", page, StringComparison.Ordinal);
        Assert.Contains("\"InProgress\" when task.RewardStars > 0 => (\"submit\",", page, StringComparison.Ordinal);
        Assert.Contains("_tasksApi.SubmitForApprovalAsync(task.Id)", page, StringComparison.Ordinal);
        Assert.Contains("_tasksApi.RunActionAsync(task.Id, action)", page, StringComparison.Ordinal);
        Assert.Contains("excludeRecurring: true", page, StringComparison.Ordinal);
        Assert.Contains("(!excludeRecurring || !task.IsRecurring)", page, StringComparison.Ordinal);
    }

    [Fact]
    public void Parent_recurring_routine_setup_supports_picture_category_frequency_and_child_assignment()
    {
        var createPage = File.ReadAllText(FindRepoFile("src/FamilyOS.Maui/Pages/TasksPage.Create.cs"));
        var apiClient = File.ReadAllText(FindRepoFile("src/FamilyOS.Maui/Services/TasksApiClient.cs"));

        Assert.Contains("Picture routine", createPage, StringComparison.Ordinal);
        Assert.Contains("Choose a picture", createPage, StringComparison.Ordinal);
        Assert.Contains("How often?", createPage, StringComparison.Ordinal);
        Assert.Contains("Who is this routine for?", createPage, StringComparison.Ordinal);
        Assert.Contains("DefaultAssigneeMemberId: assigneeId", createPage, StringComparison.Ordinal);
        Assert.Contains("Category: category", createPage, StringComparison.Ordinal);
        Assert.Contains("When should this routine happen?", createPage, StringComparison.Ordinal);
        Assert.Contains("PreferredTime: preferredTime", createPage, StringComparison.Ordinal);
        Assert.Contains("PreferredTime = null", apiClient, StringComparison.Ordinal);
        Assert.Contains("CreateRecurrenceBody(", createPage, StringComparison.Ordinal);
        Assert.Contains("Guid? DefaultAssigneeMemberId = null, string? Category = null", apiClient, StringComparison.Ordinal);
        var recurrenceDomain = File.ReadAllText(FindRepoFile("src/FamilyOS.Domain/Tasks/RecurrenceDefinition.cs"));
        Assert.Contains("public TimeOnly? PreferredTime", recurrenceDomain, StringComparison.Ordinal);
        Assert.Contains("when.Add(PreferredTime.Value.ToTimeSpan())", recurrenceDomain, StringComparison.Ordinal);
        var migration = FindRepoFile("src/FamilyOS.Infrastructure/Persistence/Migrations/20261209010000_AddPreferredRoutineTime.cs");
        Assert.True(File.Exists(migration));
    }

    private static string FindRepoFile(string relative)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, relative);
            if (File.Exists(candidate))
                return candidate;
            if (File.Exists(Path.Combine(dir.FullName, "FamilyOS.sln")) ||
                File.Exists(Path.Combine(dir.FullName, "Directory.Build.props")))
            {
                candidate = Path.Combine(dir.FullName, relative);
                if (File.Exists(candidate))
                    return candidate;
            }
            dir = dir.Parent;
        }

        var fromCwd = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), relative));
        if (File.Exists(fromCwd))
            return fromCwd;

        throw new FileNotFoundException($"Could not locate {relative}");
    }
}
