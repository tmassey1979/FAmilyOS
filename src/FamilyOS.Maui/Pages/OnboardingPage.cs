using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls.Shapes;
using FamilyOS.Maui.Controls;
using FamilyOS.Maui.Services;
using FamilyOS.Maui.Services.Api;
using FamilyApiException = FamilyOS.Maui.Services.FamilyApiException;

namespace FamilyOS.Maui.Pages;

/// <summary>Guided post-sign-in flow: join an existing family or configure a new family and plan.</summary>
public sealed class OnboardingPage : ContentPage
{
    private readonly IAuthSessionService _auth;
    private readonly OnboardingApiClient _api;
    private readonly MeApiClient _meApi;
    private readonly StartupDiagnosticsService _diagnostics;
    private readonly ISubscriptionPurchaseService _subscriptions;
    private readonly PendingInviteLinkService _pendingInviteLinks;
    private readonly Entry _loginEmail = new() { Placeholder = "Email address", Keyboard = Keyboard.Email, ReturnType = ReturnType.Next, MaxLength = 254 };
    private readonly Entry _password = new() { Placeholder = "Password", IsPassword = true, ReturnType = ReturnType.Next };
    private readonly Entry _oneTimeCode = new() { Placeholder = "Authenticator code (if enabled)", Keyboard = Keyboard.Numeric, MaxLength = 6 };
    private readonly Entry _registerEmail = new() { Placeholder = "Email address", Keyboard = Keyboard.Email, MaxLength = 254, ReturnType = ReturnType.Next };
    private readonly Entry _registerDisplayName = new() { Placeholder = "Display name (optional)", MaxLength = 80 };
    private readonly Entry _registerPassword = new() { Placeholder = "Password (12 characters minimum)", IsPassword = true, MaxLength = 128 };
    private readonly Entry _registerConfirmPassword = new() { Placeholder = "Confirm password", IsPassword = true, MaxLength = 128 };
    private readonly Entry _familyName = new() { Placeholder = "Family name" };
    private readonly Entry _displayName = new() { Placeholder = "Your display name (optional)" };
    private readonly Entry _email = new() { Placeholder = "Email (optional)", Keyboard = Keyboard.Email };
    private readonly Entry _inviteCode = new() { Placeholder = "Invite code", CharacterSpacing = 1 };
    private readonly Entry _joinName = new() { Placeholder = "Your display name (optional)" };
    private readonly Label _status = new() { FontSize = 13 };
    private readonly Label _invitePreview = new() { FontSize = 14, IsVisible = false };
    private readonly Label _planSummary = new() { FontSize = 14 };
    private readonly Picker _billingCadence = new() { Title = "Billing period" };
    private readonly FoButton _featuresRoadmap = new() { Title = "See everything included + roadmap", Variant = FoButtonVariant.Secondary };
    private readonly FoButton _retryPricing = new() { Title = "Retry price lookup", Variant = FoButtonVariant.Secondary };
    private readonly Entry _referralCode = new() { Placeholder = "Enter referral code" };
    private readonly FoButton _redeemReferralCode = new() { Title = "Apply free access code", Variant = FoButtonVariant.Accent };
    private readonly CheckBox _legalAcceptance = new();
    private readonly FoButton _termsLink = new() { Title = "Terms of Service ↗", Variant = FoButtonVariant.Secondary };
    private readonly FoButton _privacyLink = new() { Title = "Privacy Policy ↗", Variant = FoButtonVariant.Secondary };
    private readonly FoButton _eulaLink = new() { Title = "End User License ↗", Variant = FoButtonVariant.Secondary };
    private readonly FoButton _billingTermsLink = new() { Title = "Subscription Terms ↗", Variant = FoButtonVariant.Secondary };
    private readonly FoButton _acceptableUseLink = new() { Title = "Acceptable Use ↗", Variant = FoButtonVariant.Secondary };
    private readonly FoButton _locationConsentLink = new() { Title = "Read Location & Safety Consent ↗", Variant = FoButtonVariant.Secondary };
    private SubscriptionPricingOptions? _pricingOptions;
    private readonly FoButton _signIn = new() { Title = "Sign in" };
    private readonly FoButton _showRegister = new() { Title = "Create a new account", Variant = FoButtonVariant.Secondary };
    private readonly FoButton _register = new() { Title = "Create account" };
    private readonly FoButton _backToSignIn = new() { Title = "Back to sign in", Variant = FoButtonVariant.Secondary };
    private readonly FoButton _haveInvite = new() { Title = "I have an invite code" };
    private readonly FoButton _createNew = new() { Title = "Create a new family", Variant = FoButtonVariant.Secondary };
    private readonly FoButton _continueToSubscription = new() { Title = "Create household" };
    private readonly FoButton _activateTestPlan = new() { Title = "Activate test plan — no charge" };
    private readonly FoButton _create = new() { Title = "Create household" };
    private readonly FoButton _restorePurchases = new() { Title = "Restore purchases", Variant = FoButtonVariant.Secondary };
    private readonly FoButton _preview = new() { Title = "Check invite", Variant = FoButtonVariant.Secondary };
    private readonly FoButton _join = new() { Title = "Join household" };
    private Border? _signInCard;
    private Border? _registerCard;
    private Border? _choiceCard;
    private Border? _joinCard;
    private Border? _subscriptionCard;
    private Border? _createCard;
    private bool _signedIn;
    private bool _busy;
    private bool _householdCreated;
    private FoButton? _busyButton;
    private InvitePreviewDto? _currentInvite;
    private SubscriptionPlan? _activePlan;

    public event EventHandler? HouseholdReady;
    public event EventHandler? SessionAuthenticated;

    public OnboardingPage(
        IAuthSessionService auth,
        OnboardingApiClient api,
        MeApiClient meApi,
        StartupDiagnosticsService diagnostics,
        ISubscriptionPurchaseService subscriptions,
        PendingInviteLinkService pendingInviteLinks)
    {
        _auth = auth;
        _api = api;
        _meApi = meApi;
        _diagnostics = diagnostics;
        _subscriptions = subscriptions;
        _pendingInviteLinks = pendingInviteLinks;
        Title = "Get started";
        _status.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
        _signIn.Clicked += async (_, _) => await SignInAsync();
        _showRegister.Clicked += (_, _) => ShowRegistrationStep();
        _register.Clicked += async (_, _) => await RegisterAccountAsync();
        _backToSignIn.Clicked += (_, _) => ShowSignInStep();
        _haveInvite.Clicked += (_, _) => ShowInviteStep();
        _createNew.Clicked += (_, _) => ShowCreateStep();
        _continueToSubscription.Clicked += async (_, _) => await CreateHouseholdAsync();
        _activateTestPlan.Clicked += async (_, _) => await ActivateTestPlanAsync();
#if DEBUG
        _create.Clicked += async (_, _) => await ContinueAfterSubscriptionAsync();
#else
        _create.Clicked += async (_, _) => await PurchaseSubscriptionAsync();
        _restorePurchases.Clicked += async (_, _) => await RestorePurchasesAsync();
#endif
        _preview.Clicked += async (_, _) => await PreviewInviteAsync();
        _join.Clicked += async (_, _) => await JoinHouseholdAsync();
        _billingCadence.Items.Add("Monthly");
        _billingCadence.Items.Add("Annually");
        _billingCadence.SelectedIndex = 0;
        _billingCadence.SelectedIndexChanged += (_, _) => UpdatePlanSummary();
        _legalAcceptance.CheckedChanged += (_, _) => UpdateEnabledState();
        _featuresRoadmap.Clicked += async (_, _) => await ShowFeaturesAndRoadmapAsync();
        _retryPricing.Clicked += async (_, _) => await LoadPricingOptionsAsync();
        _referralCode.TextChanged += (_, _) => UpdateEnabledState();
        _redeemReferralCode.Clicked += async (_, _) => await RedeemReferralCodeAsync();
        _termsLink.Clicked += async (_, _) => await OpenLegalDocumentAsync("TERMS_OF_SERVICE.md");
        _privacyLink.Clicked += async (_, _) => await OpenLegalDocumentAsync("PRIVACY_POLICY.md");
        _eulaLink.Clicked += async (_, _) => await OpenLegalDocumentAsync("END_USER_LICENSE_AGREEMENT.md");
        _billingTermsLink.Clicked += async (_, _) => await OpenLegalDocumentAsync("SUBSCRIPTION_BILLING_TERMS.md");
        _acceptableUseLink.Clicked += async (_, _) => await OpenLegalDocumentAsync("ACCEPTABLE_USE_POLICY.md");
        _locationConsentLink.Clicked += async (_, _) => await OpenLegalDocumentAsync("LOCATION_AND_SAFETY_CONSENT.md");

        var logo = new Image
        {
            Source = ImageSource.FromFile("familyos_wordmark.png"),
            Aspect = Aspect.AspectFit,
            WidthRequest = 205,
            HeightRequest = 50,
            HorizontalOptions = LayoutOptions.Center
        };
        var heading = new Label
        {
            Text = "Your family, in sync.",
            FontSize = 25,
            FontAttributes = FontAttributes.Bold,
            TextColor = Colors.White,
            HorizontalTextAlignment = TextAlignment.Center
        };
        var heroSubtitle = new Label
        {
            Text = "One place to make everyday life easier.",
            FontSize = 14,
            TextColor = Color.FromArgb("#F1F7FF"),
            HorizontalTextAlignment = TextAlignment.Center
        };
        var brandHero = new Border
        {
            Padding = new Thickness(22, 24),
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(26) },
            Background = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(Color.FromArgb("#2677C8"), 0f),
                    new GradientStop(Color.FromArgb("#159D91"), 0.58f),
                    new GradientStop(Color.FromArgb("#5B62B8"), 1f)
                },
                new Point(0, 0),
                new Point(1, 1)),
            Content = new VerticalStackLayout
            {
                Spacing = 10,
                Children = { logo, heading, heroSubtitle }
            }
        };
        var intro = new Label
        {
            Text = "Sign in or create an account to get started.",
            FontSize = 14,
            HorizontalTextAlignment = TextAlignment.Center,
            TextColor = Color.FromArgb("#66738D")
        };

        BackgroundColor = Color.FromArgb("#F6F9FF");
        _signInCard = Card("Welcome back", new View[] { InputField(_loginEmail), InputField(_password), InputField(_oneTimeCode), _signIn, _showRegister });
        _registerCard = Card("Create your FamilyOS account", new View[]
        {
            InputField(_registerEmail), InputField(_registerDisplayName), InputField(_registerPassword), InputField(_registerConfirmPassword),
            new Label { Text = "Use at least 12 characters with an uppercase letter, a lowercase letter, and a number. We’ll email a verification link; verify your address before signing in.", FontSize = 12 },
            _register, _backToSignIn
        });
        _registerCard.IsVisible = false;
        _choiceCard = Card("Are you joining an existing family?", new View[]
        {
            new Label { Text = "If someone invited you, use their code. Otherwise, set up a new family.", FontSize = 13 },
            _haveInvite,
            _createNew
        });
        _choiceCard.IsVisible = false;

        var membershipHero = new Border
        {
            Padding = 22,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(20) },
            Background = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(Color.FromArgb("#173B67"), 0f),
                    new GradientStop(Color.FromArgb("#176B75"), 1f)
                },
                new Point(0, 0),
                new Point(1, 1)),
            Content = new VerticalStackLayout
            {
                Spacing = 8,
                Children =
                {
                    new Label { Text = "ONE MEMBERSHIP. YOUR WHOLE FAMILY.", FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, CharacterSpacing = 1.2 },
                    new Label { Text = "Make family life work better.", FontSize = 26, FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
                    new Label { Text = "Every FamilyOS feature is included. One simple subscription, shared across your household.", FontSize = 14, TextColor = Colors.White }
                }
            }
        };
        var legalAgreementRow = new HorizontalStackLayout
        {
            Spacing = 10,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                _legalAcceptance,
                new Label { Text = "I have read and agree to all the legal agreements listed below.", FontSize = 13, VerticalOptions = LayoutOptions.Center }
            }
        };
        var membershipHeading = new Label { Text = "FamilyOS Membership", FontSize = 20, FontAttributes = FontAttributes.Bold };
        membershipHeading.SetDynamicResource(VisualElement.StyleProperty, "TextDisplay");
        _subscriptionCard = new Border
        {
            Padding = 0,
            StrokeThickness = 0,
            BackgroundColor = Colors.Transparent,
            Content = new VerticalStackLayout
            {
                Spacing = 12,
                Children =
                {
                    membershipHeading,
                    membershipHero,
                    new Label { Text = "Everything is included. No feature tiers, no add-ons, no surprises.", FontSize = 14 },
                    _billingCadence,
                    _planSummary,
#if !DEBUG
                    _retryPricing,
#endif
                    _featuresRoadmap,
                    new Label { Text = "Have an invitation or alpha-testing code? Apply it for promotional access without a payment. This does not cancel an existing Google Play subscription.", FontSize = 13 },
                    new VerticalStackLayout { Spacing = 8, Children = { InputField(_referralCode), _redeemReferralCode } },
                    new Label { Text = "Your membership unlocks the full FamilyOS experience for your household. Google Play confirms the recurring amount and renewal details before purchase.", FontSize = 12 },
                    new Label { Text = "An introductory trial may be available to eligible new subscribers. Google Play shows the exact trial, renewal price and date before you confirm.", FontSize = 12 },
                    new Label { Text = "Before you continue", FontSize = 16, FontAttributes = FontAttributes.Bold },
                    legalAgreementRow,
                    new VerticalStackLayout { Spacing = 6, Children = { _termsLink, _privacyLink, _eulaLink, _billingTermsLink, _acceptableUseLink } },
                    new Label { Text = "Location & Safety sharing has its own separate, optional and revocable consent. Agreeing to these documents does not turn on anyone’s location sharing.", FontSize = 12 },
                    _locationConsentLink,
#if DEBUG
                    new Label { Text = "TEST MODE · No payment is collected. This local simulator does not create a real subscription or server entitlement.", FontSize = 12, TextColor = (Color)Application.Current!.Resources["AccentWarning"] },
                    _activateTestPlan,
#else
                    new Label { Text = "Prices are loaded from Google Play for your region. Checkout stays disabled if the live catalog or either billing price is unavailable.", FontSize = 12 },
                    _restorePurchases,
#endif
                    _create
                }
            }
        };
        _subscriptionCard.IsVisible = false;

        _createCard = Card("Set up your new family", new View[]
        {
            _familyName, _displayName, _email, _continueToSubscription
        });
        _createCard.IsVisible = false;

        _joinCard = Card("Join with an invite code",
            new View[] { _inviteCode, _preview, _invitePreview, _joinName, _join });
        _joinCard.IsVisible = false;

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(20, 24),
                Spacing = 16,
                Children = { brandHero, intro, _status, _signInCard, _registerCard, _choiceCard, _joinCard, _createCard, _subscriptionCard }
            }
        };
        UpdatePlanSummary();
        UpdateEnabledState();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _diagnostics.RecordCheckpoint("AUTH onboarding page appeared; checking existing session");
        try
        {
            _signedIn = !string.IsNullOrWhiteSpace(await _auth.GetAccessTokenAsync());
            if (_signedIn)
            {
                try
                {
                    var acceptance = await _api.GetLegalAgreementAcceptanceStatusAsync();
                    _legalAcceptance.IsChecked = acceptance.IsAccepted;
                }
                catch (Exception)
                {
                    _legalAcceptance.IsChecked = false;
                }
            }
            var account = _signedIn ? await _meApi.GetAsync() : null;
            if (account is not null && EnterHouseholdIfServerConfirmedAccess(account, "session check"))
                return;
            _householdCreated = account?.HasHousehold == true;
            _activePlan = _householdCreated ? await _subscriptions.GetCurrentPlanAsync() : null;
            if (_activePlan is not null)
            {
                _billingCadence.SelectedIndex = _activePlan.IsAnnual ? 1 : 0;
            }
            _diagnostics.RecordCheckpoint($"AUTH onboarding session check completed; signed_in={_signedIn}; demo_plan_active={_activePlan is not null}");
            _status.Text = _signedIn ? "You're signed in. Choose how you want to get started." : "Sign in to get started.";
            if (_signedIn && _householdCreated)
            {
                ShowSubscriptionRequired();
            }
            else if (_signedIn && _pendingInviteLinks.PendingInviteCode is { } inviteCode)
            {
                SetPendingInviteCode(inviteCode);
                ShowInviteStep();
                await PreviewInviteAsync();
            }
            else if (_signedIn)
            {
                ShowChoiceStep();
            }
        }
        catch (Exception ex)
        {
            _diagnostics.RecordCheckpoint($"AUTH onboarding session check failed; exception={ex.GetType().Name}");
            _signedIn = false;
            _status.Text = "Sign in to get started.";
        }
        UpdatePlanSummary();
        UpdateEnabledState();
        if (_householdCreated && _activePlan is null)
            await LoadPricingOptionsAsync();
    }

    /// <summary>
    /// Sends an account whose household access the server already confirmed straight into
    /// the app, so an active subscriber signing in is never shown checkout again.
    /// </summary>
    private bool EnterHouseholdIfServerConfirmedAccess(MeDto account, string stage)
    {
        var route = StartupRouteResolver.ResolveAccountAccess(
            account.HasHousehold,
            account.UserId.HasValue && account.FamilyId.HasValue && account.MemberId.HasValue);
        _diagnostics.RecordCheckpoint($"AUTH onboarding {stage} entitlement decision; route={route}; core={account.HasCoreEntitlement}; reason={account.CoreEntitlementReason ?? "unknown"}");
        if (route != AccountAccessRoute.Household)
            return false;

        _householdCreated = true;
        _status.Text = "Welcome back. Opening your household…";
        HouseholdReady?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public void ShowSubscriptionRequired()
    {
        _householdCreated = true;
        _signInCard!.IsVisible = false;
        _choiceCard!.IsVisible = false;
        _joinCard!.IsVisible = false;
        _createCard!.IsVisible = false;
        _subscriptionCard!.IsVisible = true;
        _create.Title = "Continue to FamilyOS";
        _create.IsVisible = false;
        _status.Text = "Your household is already created. Complete subscription setup to unlock FamilyOS features.";
        UpdateEnabledState();
    }

    public async Task ResetForSignedOutAsync()
    {
        await _subscriptions.ClearTestPlanAsync();
        _signedIn = false;
        _householdCreated = false;
        _activePlan = null;
        _billingCadence.SelectedIndex = 0;
        _legalAcceptance.IsChecked = false;
        _pricingOptions = null;
        _currentInvite = null;
        _signInCard!.IsVisible = true;
        _choiceCard!.IsVisible = false;
        _joinCard!.IsVisible = false;
        _createCard!.IsVisible = false;
        _subscriptionCard!.IsVisible = false;
        _inviteCode.Text = string.Empty;
        _invitePreview.Text = string.Empty;
        _invitePreview.IsVisible = false;
        _status.Text = "Sign in to get started.";
        _create.Title = "Create household";
        _activateTestPlan.Title = "Activate test plan — no charge";
        UpdatePlanSummary();
        UpdateEnabledState();
    }

    private void ShowRegistrationStep()
    {
        _signInCard!.IsVisible = false;
        _registerCard!.IsVisible = true;
        _choiceCard!.IsVisible = false;
        _joinCard!.IsVisible = false;
        _createCard!.IsVisible = false;
        _subscriptionCard!.IsVisible = false;
        _status.Text = "Create an account. We’ll email you a verification link.";
        UpdateEnabledState();
    }

    private void ShowSignInStep()
    {
        _registerCard!.IsVisible = false;
        _signInCard!.IsVisible = true;
        _status.Text = "Sign in with your email address and password.";
        UpdateEnabledState();
    }

    private async Task RegisterAccountAsync()
    {
        if (_busy) return;
        if (!string.Equals(_registerPassword.Text, _registerConfirmPassword.Text, StringComparison.Ordinal))
        {
            _status.Text = "The passwords do not match.";
            return;
        }

        _diagnostics.RecordCheckpoint("AUTH native account registration started; personal data omitted");
        SetBusy(true, "Creating your account…", _register);
        try
        {
            var result = await _api.RegisterAccountAsync(
                _registerEmail.Text ?? string.Empty,
                _registerPassword.Text ?? string.Empty,
                _registerDisplayName.Text);
            _loginEmail.Text = _registerEmail.Text;
            _password.Text = string.Empty;
            _oneTimeCode.Text = string.Empty;
            _registerPassword.Text = string.Empty;
            _registerConfirmPassword.Text = string.Empty;
            ShowSignInStep();
            _status.Text = result.Message;
            _diagnostics.RecordCheckpoint("AUTH native account registration accepted; verification email requested");
        }
        catch (FamilyApiException ex)
        {
            _status.Text = UserErrorMessage.From(ex);
        }
        catch (HttpRequestException)
        {
            _status.Text = "FamilyOS could not be reached. Check your connection and try again.";
        }
        catch (Exception ex)
        {
            _diagnostics.RecordCheckpoint($"AUTH native account registration failed; exception={ex.GetType().Name}");
            _status.Text = "Account registration could not be completed. Try again later.";
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task SignInAsync()
    {
        if (_busy) return;
        _diagnostics.RecordCheckpoint("AUTH onboarding sign-in button tapped");
        SetBusy(true, "Signing in securely…", _signIn);
        try
        {
            await _auth.SignInWithPasswordAsync(_loginEmail.Text ?? string.Empty, _password.Text ?? string.Empty, _oneTimeCode.Text);
            _password.Text = string.Empty;
            _oneTimeCode.Text = string.Empty;
            _signedIn = true;
            SessionAuthenticated?.Invoke(this, EventArgs.Empty);
            try
            {
                var acceptance = await _api.GetLegalAgreementAcceptanceStatusAsync();
                _legalAcceptance.IsChecked = acceptance.IsAccepted;
            }
            catch (Exception)
            {
                _legalAcceptance.IsChecked = false;
            }
            var account = await _meApi.GetAsync();
            if (EnterHouseholdIfServerConfirmedAccess(account, "sign-in"))
                return;
            _householdCreated = account.HasHousehold;
            _activePlan = _householdCreated ? await _subscriptions.GetCurrentPlanAsync() : null;
            if (_activePlan is not null)
            {
                _billingCadence.SelectedIndex = _activePlan.IsAnnual ? 1 : 0;
            }
            _diagnostics.RecordCheckpoint("AUTH onboarding sign-in succeeded; household state reconciled");
            _status.Text = "You're signed in. Choose how you want to get started.";
            if (_householdCreated)
            {
                ShowSubscriptionRequired();
                if (_activePlan is null)
                    await LoadPricingOptionsAsync();
            }
            else if (_pendingInviteLinks.PendingInviteCode is { } inviteCode)
            {
                SetPendingInviteCode(inviteCode);
                ShowInviteStep();
            }
            else
            {
                ShowChoiceStep();
            }
        }
        catch (OperationCanceledException)
        {
            _diagnostics.RecordCheckpoint("AUTH onboarding sign-in cancelled");
            _status.Text = "Sign-in was cancelled.";
        }
        catch (AuthenticationFlowException ex)
        {
            _diagnostics.RecordCheckpoint("AUTH onboarding sign-in ended by identity provider with a safe user-facing outcome");
            _status.Text = UserErrorMessage.From(ex);
        }
        catch (Exception ex)
        {
            _diagnostics.RecordCheckpoint($"AUTH onboarding sign-in failed; exception={ex.GetType().Name}; http_status={(ex is HttpRequestException http && http.StatusCode.HasValue ? (int)http.StatusCode.Value : 0)}");
            _status.Text = "Sign-in did not complete. Check your connection and try again.";
        }
        finally
        {
            SetBusy(false);
        }

        if (_signedIn && _pendingInviteLinks.PendingInviteCode is not null)
            await PreviewInviteAsync();
    }

    private async Task ActivateTestPlanAsync()
    {
        if (_busy || !_signedIn || !_householdCreated) return;
        if (!_legalAcceptance.IsChecked)
        {
            _status.Text = "Read and accept the listed agreements before continuing.";
            return;
        }
        SetBusy(true, "Activating local test plan…", _activateTestPlan);
        try
        {
            var plan = CurrentSelection();
            _activePlan = await _subscriptions.ActivateTestPlanAsync(plan);
            _diagnostics.RecordCheckpoint($"BILLING demo plan activated; annual={plan.IsAnnual}; location={plan.LocationEnabled}; finance={plan.FinanceEnabled}; no_store_purchase=true");
            _status.Text = "Local test plan saved after household creation. No payment was made and no server entitlement was granted.";
            _activateTestPlan.Title = "Update test plan — no charge";
            _create.Title = "Continue to FamilyOS (local test only)";
            UpdateEnabledState();
        }
        catch (Exception ex)
        {
            _diagnostics.RecordCheckpoint($"BILLING demo plan activation failed; exception={ex.GetType().Name}");
            _status.Text = "Could not save the test plan. Try again.";
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task RedeemReferralCodeAsync()
    {
        if (_busy || !_signedIn || !_householdCreated) return;
        if (!_legalAcceptance.IsChecked)
        {
            _status.Text = "Read and accept the listed agreements before applying a referral code.";
            return;
        }

        var code = _referralCode.Text?.Trim();
        if (string.IsNullOrWhiteSpace(code))
        {
            _status.Text = "Enter a referral code first.";
            return;
        }

        SetBusy(true, "Applying your access code…", _redeemReferralCode);
        try
        {
            await _api.RecordLegalAgreementAcceptanceAsync(AppInfo.VersionString);
            var redemption = await _api.RedeemReferralCodeAsync(code);
            var account = await _meApi.GetAsync();
            _diagnostics.RecordCheckpoint($"BILLING referral redemption confirmed; redeemed={redemption.Redeemed}; lifetime={redemption.LifetimeFullAccess}; core={account.HasCoreEntitlement}; location={account.HasLocationEntitlement}; finance={account.HasFinanceEntitlement}; household_scope={account.FamilyId.HasValue && account.MemberId.HasValue}");
            if (!redemption.Redeemed || !redemption.LifetimeFullAccess
                || !account.HasCoreEntitlement || !account.HasLocationEntitlement || !account.HasFinanceEntitlement
                || !account.FamilyId.HasValue || !account.MemberId.HasValue)
            {
                _status.Text = "The code was accepted, but FamilyOS could not finish activating your household. Please retry once; if it still does not continue, contact support with the latest diagnostics.";
                return;
            }

            _activePlan = new SubscriptionPlan(false, true, true);
#if DEBUG
            await _subscriptions.ActivateTestPlanAsync(_activePlan);
#endif
            _status.Text = "AlphaTesting access is active. Your household has full FamilyOS access at no cost.";
            await FinishAsync("Your free FamilyOS membership is active.");
        }
        catch (FamilyApiException)
        {
            _status.Text = "That referral code could not be applied. Check the code and try again.";
        }
        catch (Exception ex)
        {
            _diagnostics.RecordCheckpoint($"BILLING referral redemption failed; exception={ex.GetType().Name}");
            _status.Text = "FamilyOS could not apply the code right now. Check your connection and try again.";
        }
        finally
        {
            SetBusy(false);
        }
    }
    private async Task PurchaseSubscriptionAsync()
    {
        if (_busy || !_signedIn || !_householdCreated) return;
        if (!_legalAcceptance.IsChecked || (_activePlan is null && _pricingOptions is null))
        {
            _status.Text = "Read and accept the listed agreements, and wait for live Google Play pricing before purchasing.";
            return;
        }
        SetBusy(true, _activePlan is null ? "Connecting to Google Play…" : "Confirming your membership…", _create);
        try
        {
            await _api.RecordLegalAgreementAcceptanceAsync(AppInfo.VersionString);
            var result = await _subscriptions.PurchaseAsync(CurrentSelection());
            if (result.ActivePlan is not null)
                _activePlan = result.ActivePlan;

            switch (result.Outcome)
            {
                case SubscriptionPurchaseOutcome.Completed:
                    _activePlan = result.ActivePlan;
                    _status.Text = "Your subscription was verified by FamilyOS.";
                    await FinishAsync("Your household is ready.");
                    break;
                case SubscriptionPurchaseOutcome.Pending:
                    _status.Text = result.Message ?? "Google Play is processing your payment. Access unlocks after confirmation.";
                    break;
                case SubscriptionPurchaseOutcome.Cancelled:
                    _status.Text = result.Message ?? "Purchase cancelled. No new entitlement was granted.";
                    break;
                case SubscriptionPurchaseOutcome.PartiallyCompleted:
                    _status.Text = result.Message ?? "Your membership is partially confirmed. Restore purchases or contact support before continuing.";
                    break;
                default:
                    _status.Text = result.Message ?? "FamilyOS could not verify the Google Play purchase.";
                    break;
            }
        }
        catch (OperationCanceledException)
        {
            _status.Text = "Purchase flow was cancelled.";
        }
        catch (FamilyApiException ex)
        {
            _status.Text = "FamilyOS could not record your agreement: " + UserErrorMessage.From(ex);
        }
        catch (Exception ex)
        {
            _diagnostics.RecordCheckpoint($"BILLING Play purchase flow failed; exception={ex.GetType().Name}");
            _status.Text = "Google Play could not complete the purchase. Try again or restore purchases.";
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task RestorePurchasesAsync()
    {
        if (_busy || !_signedIn || !_householdCreated) return;
        SetBusy(true, "Checking Google Play purchases…", _restorePurchases);
        try
        {
            var result = await _subscriptions.RestoreAsync();
            if (result.Outcome == SubscriptionPurchaseOutcome.Completed && result.ActivePlan is not null)
            {
                _activePlan = result.ActivePlan;
                _billingCadence.SelectedIndex = result.ActivePlan.IsAnnual ? 1 : 0;
                _status.Text = "Your verified subscription was restored. Continue to FamilyOS when ready.";
                UpdatePlanSummary();
            }
            else
            {
                _status.Text = result.Message ?? "No active FamilyOS subscription could be restored.";
            }
        }
        catch (Exception ex)
        {
            _diagnostics.RecordCheckpoint($"BILLING restore flow failed; exception={ex.GetType().Name}");
            _status.Text = "Google Play purchases could not be restored. Try again.";
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task ContinueAfterSubscriptionAsync()
    {
        if (_busy || !_signedIn || !_householdCreated) return;
        if (!_legalAcceptance.IsChecked)
        {
            _status.Text = "Read and accept the listed agreements before continuing.";
            return;
        }
        if (_activePlan is null || await _subscriptions.GetCurrentPlanAsync() is null)
        {
            _status.Text = "A verified subscription is required before continuing. The local test plan is not a real purchase.";
            return;
        }

        try
        {
            await _api.RecordLegalAgreementAcceptanceAsync(AppInfo.VersionString);
            await FinishAsync("Your household is ready.");
        }
        catch (Exception ex)
        {
            _diagnostics.RecordCheckpoint($"LEGAL acceptance recording failed; exception={ex.GetType().Name}");
            _status.Text = "FamilyOS could not record your agreement. Check your connection and try again.";
        }
    }

    private async Task CreateHouseholdAsync()
    {
        if (_busy || !_signedIn) return;
        if (_householdCreated)
        {
            _status.Text = "This household has already been created. Complete subscription setup below.";
            return;
        }
        if (string.IsNullOrWhiteSpace(_familyName.Text))
        {
            _status.Text = "Enter a name for your family.";
            return;
        }

        _diagnostics.RecordCheckpoint("AUTH household creation started; input values omitted");
        SetBusy(true, "Creating your household…", _continueToSubscription);
        try
        {
            _status.Text = "Checking secure connection to FamilyOS…";
            var apiReachable = await _api.ProbeApiHealthAsync();
            if (!apiReachable)
            {
                _diagnostics.RecordCheckpoint("AUTH household creation stopped; API health probe failed; no household POST was sent");
                _status.Text = "FamilyOS could not be reached securely. No household was created. Please share the latest diagnostics.";
                return;
            }

            _status.Text = "Connection verified. Creating your household…";
            await _api.CreateFamilyAsync(
                _familyName.Text.Trim(),
                _displayName.Text,
                _email.Text,
                TimeZoneInfo.Local.Id);
            _diagnostics.RecordCheckpoint("AUTH household creation API succeeded; subscription onboarding follows");
            _householdCreated = true;
            _create.Title = "Continue to FamilyOS";
            _create.IsVisible = false;
            _subscriptionCard!.IsVisible = true;
            _createCard!.IsVisible = false;
            _status.Text = "Your household has been created. Choose a billing period and activate your FamilyOS membership.";
            await LoadPricingOptionsAsync();
            UpdateEnabledState();
        }
        catch (FamilyApiException ex)
        {
            _diagnostics.RecordCheckpoint($"AUTH household creation rejected; status={(int)ex.StatusCode}");
            if ((int)ex.StatusCode >= 500 && await TryRecoverCreatedHouseholdAsync())
                return;
            _status.Text = UserErrorMessage.From(ex);
        }
        catch (HttpRequestException ex)
        {
            _diagnostics.RecordCheckpoint($"AUTH household creation network failure; exception={ex.GetType().Name}; http_status={(ex.StatusCode.HasValue ? (int)ex.StatusCode.Value : 0)}");
            if (await TryRecoverCreatedHouseholdAsync())
                return;
            _status.Text = "FamilyOS could not be reached. Check your connection and try again.";
        }
        catch (OperationCanceledException ex)
        {
            _diagnostics.RecordCheckpoint($"AUTH household creation interrupted; exception={ex.GetType().Name}");
            if (await TryRecoverCreatedHouseholdAsync())
                return;
            _status.Text = "Household creation was interrupted. Check your connection; you can safely try again.";
        }
        catch (Exception ex)
        {
            _diagnostics.RecordCheckpoint($"AUTH household creation failed; exception={ex.GetType().Name}");
            if (await TryRecoverCreatedHouseholdAsync())
                return;
            _status.Text = "The household could not be confirmed. Check your connection and try again.";
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task<bool> TryRecoverCreatedHouseholdAsync()
    {
        try
        {
            // A timeout or lost response can happen after the server commits the
            // household. Reconcile against the authenticated identity endpoint
            // before allowing another POST that could create a duplicate.
            var me = await _meApi.GetAsync();
            if (!me.HasHousehold)
                return false;

            _householdCreated = true;
            _create.Title = "Continue to FamilyOS";
            _create.IsVisible = false;
            _subscriptionCard!.IsVisible = true;
            _createCard!.IsVisible = false;
            _status.Text = "FamilyOS confirmed your household was created. Continue with subscription setup.";
            _diagnostics.RecordCheckpoint("AUTH household creation recovered from /api/me; duplicate create prevented");
            await LoadPricingOptionsAsync();
            UpdateEnabledState();
            return true;
        }
        catch (Exception ex)
        {
            // Recovery is best-effort; preserve the original failure message and
            // never assume a household exists when the identity check also fails.
            _diagnostics.RecordCheckpoint($"AUTH household creation reconciliation failed; exception={ex.GetType().Name}");
            return false;
        }
    }

    public void SetPendingInviteCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
            return;

        _inviteCode.Text = code;
        _currentInvite = null;
        _invitePreview.IsVisible = false;
        if (_signedIn)
            ShowInviteStep();
        else
            _status.Text = "An invitation is ready. Sign in to preview and join the household.";
    }

    private async Task PreviewInviteAsync()
    {
        if (_busy) return;
        if (string.IsNullOrWhiteSpace(_inviteCode.Text))
        {
            _status.Text = "Enter the invitation code first.";
            return;
        }

        _diagnostics.RecordCheckpoint("AUTH invite preview started; invite code omitted");
        SetBusy(true, "Checking invitation…", _preview);
        try
        {
            _currentInvite = await _api.PreviewInviteAsync(_inviteCode.Text);
            _diagnostics.RecordCheckpoint($"AUTH invite preview completed; open={_currentInvite.IsOpen}; role={_currentInvite.Role}");
            _invitePreview.Text = $"{_currentInvite.FamilyName} · {_currentInvite.Role} · " +
                (_currentInvite.IsOpen ? $"Expires {_currentInvite.ExpiresAtUtc.ToLocalTime():g}" : "This invitation is closed");
            _invitePreview.IsVisible = true;
            _status.Text = _currentInvite.IsOpen
                ? "Invitation found. Sign in and join when you're ready."
                : "This invitation is expired, revoked, or already used.";
        }
        catch (FamilyApiException ex)
        {
            _currentInvite = null;
            _invitePreview.IsVisible = false;
            _status.Text = UserErrorMessage.From(ex);
        }
        catch (Exception)
        {
            _currentInvite = null;
            _invitePreview.IsVisible = false;
            _status.Text = "Could not check that invitation. Try again.";
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task JoinHouseholdAsync()
    {
        if (_busy || !_signedIn) return;
        if (_currentInvite is null || !_currentInvite.IsOpen)
        {
            _status.Text = "Check a valid invitation before joining.";
            return;
        }

        DateOnly? dateOfBirth = null;
        if (string.Equals(_currentInvite.Role, "Child", StringComparison.OrdinalIgnoreCase)
            || string.Equals(_currentInvite.Role, "Teen", StringComparison.OrdinalIgnoreCase))
        {
            var birthDateText = await DisplayPromptAsync(
                "Date of birth",
                "This Child/Teen account needs a birth date. Enter it as YYYY-MM-DD.",
                "Continue",
                "Cancel",
                placeholder: "YYYY-MM-DD");
            if (birthDateText is null) return;
            if (!DateOnly.TryParseExact(
                    birthDateText.Trim(),
                    "yyyy-MM-dd",
                    System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None,
                    out var parsedBirthDate))
            {
                _status.Text = "Enter the birth date as YYYY-MM-DD.";
                return;
            }
            dateOfBirth = parsedBirthDate;
        }

        _diagnostics.RecordCheckpoint("AUTH accept-invitation started; invite code omitted");
        SetBusy(true, "Joining household…", _join);
        try
        {
            await _api.AcceptInviteAsync(_inviteCode.Text, _joinName.Text, dateOfBirth);
            _pendingInviteLinks.Clear();
            _diagnostics.RecordCheckpoint("AUTH accept-invitation API succeeded");
            await FinishAsync($"You've joined {_currentInvite.FamilyName}.", "//family");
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
            _status.Text = "The invitation could not be accepted. Try again.";
        }
        finally
        {
            SetBusy(false);
        }
    }

    private SubscriptionPlan CurrentSelection()
        => new(_billingCadence.SelectedIndex == 1, true, true);

    private void UpdatePlanSummary()
    {
#if DEBUG
        _planSummary.Text = "Full FamilyOS membership · Debug test mode · No real payment";
#else
        if (_pricingOptions is null)
        {
            _planSummary.Text = "Live Google Play pricing is unavailable. Retry before purchasing.";
            return;
        }

        _planSummary.Text = _billingCadence.SelectedIndex == 1
            ? $"{_pricingOptions.AnnualPrice} / year\nSave {_pricingOptions.AnnualSavings} compared with 12 monthly payments."
            : $"{_pricingOptions.MonthlyPrice} / month\nBilled monthly. Cancel through Google Play.";
#endif
    }

    private async Task LoadPricingOptionsAsync()
    {
#if !DEBUG
        try { _pricingOptions = await _subscriptions.GetPricingOptionsAsync(); }
        catch (Exception ex)
        {
            _diagnostics.RecordCheckpoint($"BILLING localized price lookup failed; exception={ex.GetType().Name}");
            _pricingOptions = null;
        }
#endif
        UpdatePlanSummary();
        UpdateEnabledState();
    }

    private async Task ShowFeaturesAndRoadmapAsync()
    {
        var details = string.Join(Environment.NewLine,
            "INCLUDED WITH YOUR MEMBERSHIP",
            "• Family dashboard, profiles and shared household settings",
            "• Tasks, chores, routines, requests and approvals",
            "• Shared calendar and family chat",
            "• Location sharing, saved places and safety check-ins (with each member’s consent)",
            "• Meal planning, recipes and family preferences",
            "• Family finances: budgets, bills, accounts and allowances",
            "• Shopping, procurement, notifications and household coordination",
            "",
            "ON THE ROADMAP",
            "• Smarter AI-assisted family planning and suggestions",
            "• More integrations and automated workflows",
            "• Richer household insights and reporting",
            "",
            "Roadmap items are planned work, not current features or guaranteed delivery dates.");
        await DisplayAlertAsync("Your FamilyOS membership", details, "Sounds good");
    }

    private static async Task OpenLegalDocumentAsync(string fileName)
    {
        await Launcher.OpenAsync(new Uri("https://github.com/tmassey1979/FAmilyOS/blob/main/docs/legal/" + Uri.EscapeDataString(fileName)));
    }

    private static View ToggleRow(string title, Switch toggle)
    {
        var grid = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 12,
            Children = { new Label { Text = title, VerticalOptions = LayoutOptions.Center, FontSize = 14 }, toggle }
        };
        Grid.SetColumn(toggle, 1);
        return grid;
    }

    private async Task FinishAsync(string message, string destination = "//family")
    {
        _status.Text = message;
        await DisplayAlertAsync("FamilyOS", message, "Continue");

        // App owns the startup Window and replaces its onboarding page with AppShell
        // only after the API confirms household scope. Navigating Shell.Current here
        // can target a detached Shell and leave the visible onboarding page unchanged.
        HouseholdReady?.Invoke(this, EventArgs.Empty);
    }

    private void ShowChoiceStep()
    {
        _signInCard!.IsVisible = false;
        _choiceCard!.IsVisible = true;
        _joinCard!.IsVisible = false;
        _createCard!.IsVisible = false;
        _subscriptionCard!.IsVisible = false;
        _status.Text = "Do you have an invitation code?";
        UpdateEnabledState();
    }

    private void ShowInviteStep()
    {
        _choiceCard!.IsVisible = false;
        _joinCard!.IsVisible = true;
        _createCard!.IsVisible = false;
        _subscriptionCard!.IsVisible = false;
        _status.Text = "Enter the code you received to join your family. No subscription is needed to join.";
        UpdateEnabledState();
    }

    private void ShowCreateStep()
    {
        _choiceCard!.IsVisible = false;
        _joinCard!.IsVisible = false;
        _createCard!.IsVisible = true;
        _subscriptionCard!.IsVisible = false;
        _status.Text = "First, tell us what to call your family.";
        UpdateEnabledState();
    }

    private void ShowSubscriptionStep()
    {
        _status.Text = _householdCreated
            ? "Choose the subscription for your household."
            : "Create your household before choosing a subscription.";
        UpdateEnabledState();
    }

    private void SetBusy(bool busy, string? message = null, FoButton? activeButton = null)
    {
        if (!busy && _busyButton is not null)
        {
            _busyButton.IsLoading = false;
            _busyButton = null;
        }

        _busy = busy;
        if (busy && activeButton is not null)
        {
            _busyButton = activeButton;
            activeButton.IsLoading = true;
        }

        if (message is not null) _status.Text = message;
        UpdateEnabledState();
    }

    private void UpdateEnabledState()
    {
        _signIn.IsEnabled = !_busy && !_signedIn;
        _showRegister.IsEnabled = !_busy && !_signedIn;
        _register.IsEnabled = !_busy;
        _backToSignIn.IsEnabled = !_busy;
        _registerEmail.IsEnabled = !_busy;
        _registerDisplayName.IsEnabled = !_busy;
        _registerPassword.IsEnabled = !_busy;
        _registerConfirmPassword.IsEnabled = !_busy;
        _loginEmail.IsEnabled = !_busy && !_signedIn;
        _password.IsEnabled = !_busy && !_signedIn;
        _oneTimeCode.IsEnabled = !_busy && !_signedIn;
        _haveInvite.IsEnabled = !_busy && _signedIn;
        _createNew.IsEnabled = !_busy && _signedIn;
        _continueToSubscription.IsEnabled = !_busy && _signedIn;
        _billingCadence.IsEnabled = !_busy && _signedIn;
        _referralCode.IsEnabled = !_busy && _signedIn && _householdCreated;
        _redeemReferralCode.IsEnabled = !_busy && _signedIn && _householdCreated
            && _legalAcceptance.IsChecked && !string.IsNullOrWhiteSpace(_referralCode.Text);
        _activateTestPlan.IsEnabled = !_busy && _signedIn && _legalAcceptance.IsChecked;
        _retryPricing.IsEnabled = !_busy && _signedIn && _householdCreated;
        _retryPricing.IsVisible = _householdCreated && _activePlan is null && _pricingOptions is null;
#if DEBUG
        _create.IsEnabled = !_busy && _signedIn && _householdCreated && _activePlan is not null && _legalAcceptance.IsChecked;
        _create.IsVisible = _householdCreated && _activePlan is not null;
#else
        _billingCadence.IsEnabled = !_busy && _signedIn && _activePlan is null;
        _create.Title = _activePlan is null ? "Unlock FamilyOS" : "Continue to FamilyOS";
        _create.IsEnabled = !_busy && _signedIn && _householdCreated
            && _legalAcceptance.IsChecked && (_activePlan is not null || _pricingOptions is not null);
        _create.IsVisible = _householdCreated;
        _restorePurchases.IsEnabled = !_busy && _signedIn && _householdCreated && _activePlan is null;
        _restorePurchases.IsVisible = _householdCreated && _activePlan is null;
#endif
        _preview.IsEnabled = !_busy;
        _join.IsEnabled = !_busy && _signedIn && _currentInvite?.IsOpen == true;
        if (_signInCard is not null && _signedIn) _signInCard.IsVisible = false;
    }

    private static View InputField(Entry entry)
    {
        entry.BackgroundColor = Colors.Transparent;
        entry.TextColor = Color.FromArgb("#202B45");
        entry.PlaceholderColor = Color.FromArgb("#8995AA");
        entry.FontSize = 16;
        entry.MinimumHeightRequest = 52;
        return new Border
        {
            Padding = new Thickness(14, 2),
            Stroke = Color.FromArgb("#DCE4F4"),
            StrokeThickness = 1,
            BackgroundColor = Colors.White,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(15) },
            Content = entry
        };
    }

    private static Border Card(string title, IEnumerable<View> children)
    {
        var heading = new Label { Text = title, FontSize = 17, FontAttributes = FontAttributes.Bold };
        heading.SetDynamicResource(VisualElement.StyleProperty, "TextBodyStrong");
        var stack = new VerticalStackLayout { Spacing = 10 };
        stack.Children.Add(heading);
        foreach (var child in children) stack.Children.Add(child);
        var border = new Border { Padding = 16, Content = stack };
        border.SetDynamicResource(VisualElement.StyleProperty, "FoCardFrameStyle");
        return border;
    }
}
