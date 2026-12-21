import json
import subprocess
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2]


class KeycloakAuthConfigurationTests(unittest.TestCase):
    def test_both_realm_exports_keep_pkce_and_offer_optional_totp(self):
        paths = (
            ROOT / "docker/keycloak/realm-export.json",
            ROOT / "deploy/familyos/keycloak/realm-export.json",
        )

        for path in paths:
            with self.subTest(path=str(path)):
                realm = json.loads(path.read_text(encoding="utf-8"))
                mobile = next(
                    client for client in realm["clients"]
                    if client["clientId"] == "familyos-mobile"
                )

                self.assertTrue(realm["verifyEmail"])
                self.assertTrue(realm["loginWithEmailAllowed"])
                self.assertTrue(mobile["publicClient"])
                self.assertTrue(mobile["standardFlowEnabled"])
                self.assertTrue(mobile["directAccessGrantsEnabled"])
                self.assertEqual("S256", mobile["attributes"]["pkce.code.challenge.method"])
                self.assertEqual("totp", realm["otpPolicyType"])
                self.assertEqual("HmacSHA1", realm["otpPolicyAlgorithm"])
                self.assertEqual(6, realm["otpPolicyDigits"])
                self.assertEqual(30, realm["otpPolicyPeriod"])

                forced_actions = {
                    action.get("alias")
                    for action in realm.get("requiredActions", [])
                    if action.get("enabled") and action.get("defaultAction")
                }
                self.assertNotIn("CONFIGURE_TOTP", forced_actions)

    def test_native_credential_sign_in_uses_public_client_and_secure_token_storage(self):
        auth = (ROOT / "src/FamilyOS.Maui/Services/KeycloakAuthService.cs").read_text(encoding="utf-8")
        onboarding = (ROOT / "src/FamilyOS.Maui/Pages/OnboardingPage.cs").read_text(encoding="utf-8")
        interface = (ROOT / "src/FamilyOS.Maui/Services/IAuthSessionService.cs").read_text(encoding="utf-8")
        entrypoint = (ROOT / "docker/keycloak/entrypoint.sh").read_text(encoding="utf-8")

        self.assertIn('["grant_type"] = "password"', auth)
        self.assertIn('["client_id"] = ClientId', auth)
        self.assertIn('form["totp"] = oneTimeCode.Trim()', auth)
        self.assertIn("await SaveTokensAsync(tokens, fallbackRefreshToken: null);", auth)
        self.assertIn("SignInWithPasswordAsync", interface)
        self.assertIn('directAccessGrantsEnabled=true', entrypoint)
        self.assertNotIn('directAccessGrantsEnabled=false', entrypoint)
        self.assertIn('Placeholder = "Email address"', onboarding)
        self.assertNotIn('Placeholder = "Username or email"', onboarding)
        self.assertIn('_auth.SignInWithPasswordAsync(_loginEmail.Text', onboarding)
        self.assertIn('InputField(_loginEmail)', onboarding)
        self.assertIn('Placeholder = "Password", IsPassword = true', onboarding)
        self.assertIn('Placeholder = "Authenticator code (if enabled)"', onboarding)
        self.assertIn("await _auth.SignInWithPasswordAsync", onboarding)
        self.assertNotIn('RecordCheckpoint($"AUTH native credential sign-in started; username={username}', auth)

    def test_native_registration_uses_server_service_account_and_email_verification(self):
        controller = (ROOT / "src/FamilyOS.Api/Controllers/AuthController.cs").read_text(encoding="utf-8")
        onboarding = (ROOT / "src/FamilyOS.Maui/Pages/OnboardingPage.cs").read_text(encoding="utf-8")
        api_client = (ROOT / "src/FamilyOS.Maui/Services/OnboardingApiClient.cs").read_text(encoding="utf-8")
        entrypoint = (ROOT / "docker/keycloak/entrypoint.sh").read_text(encoding="utf-8")
        compose = (ROOT / "deploy/familyos/docker-compose.yml").read_text(encoding="utf-8")

        self.assertIn('[HttpPost("register")]', controller)
        self.assertIn('[AllowAnonymous]', controller)
        self.assertIn('[EnableRateLimiting("account-registration")]', controller)
        self.assertIn('["grant_type"] = "client_credentials"', controller)
        self.assertIn('requiredActions = new[] { "VERIFY_EMAIL" }', controller)
        self.assertIn('new[] { "VERIFY_EMAIL" }', controller)
        self.assertIn("Keycloak:RegistrationClientSecret", controller)
        self.assertIn("manage-users", entrypoint)
        self.assertIn("passwordPolicy=length(12) and upperCase(1) and lowerCase(1) and digits(1)", entrypoint)
        self.assertIn("KEYCLOAK_REGISTRATION_CLIENT_SECRET", entrypoint)
        self.assertIn("Keycloak__RegistrationClientSecret", compose)
        self.assertIn("KEYCLOAK_SMTP_PASSWORD: ${KEYCLOAK_SMTP_PASSWORD:-}", compose)
        self.assertIn("familyos-registration", compose)
        for realm_path in (
            ROOT / "docker/keycloak/realm-export.json",
            ROOT / "deploy/familyos/keycloak/realm-export.json",
        ):
            realm = json.loads(realm_path.read_text(encoding="utf-8"))
            registration_client = next(client for client in realm["clients"] if client["clientId"] == "familyos-registration")
            self.assertTrue(registration_client["serviceAccountsEnabled"])
            self.assertFalse(registration_client["publicClient"])
            self.assertNotIn("secret", registration_client)
            self.assertIn("upperCase(1)", realm["passwordPolicy"])
            self.assertTrue(realm["bruteForceProtected"])
        self.assertIn("RegisterAccountAsync", api_client)
        self.assertIn("Create a new account", onboarding)
        self.assertIn("RegisterAccountAsync(", onboarding)
        self.assertNotIn("_registerUsername", onboarding)
        self.assertIn("InputField(_registerEmail)", onboarding)
        self.assertIn("public sealed record RegisterAccountRequest(string Email, string Password", controller)
        self.assertIn("username = email;", controller)
        self.assertIn("verify your address before signing in", onboarding)

    def test_release_build_uses_server_verified_play_checkout_and_cannot_activate_demo(self):
        program = (ROOT / "src/FamilyOS.Maui/MauiProgram.cs").read_text(encoding="utf-8")
        purchase_service = (ROOT / "src/FamilyOS.Maui/Services/SubscriptionPurchaseService.cs").read_text(encoding="utf-8")
        play_service = (ROOT / "src/FamilyOS.Maui/Services/GooglePlaySubscriptionPurchaseService.cs").read_text(encoding="utf-8")
        onboarding = (ROOT / "src/FamilyOS.Maui/Pages/OnboardingPage.cs").read_text(encoding="utf-8")

        self.assertIn("#if DEBUG\n        builder.Services.AddSingleton<ISubscriptionPurchaseService, DemoSubscriptionPurchaseService>();\n#elif ANDROID", program)
        self.assertIn("PluginGooglePlayBillingClient", program)
        self.assertIn("GooglePlaySubscriptionPurchaseService", program)
        self.assertIn("BillingNotConfiguredSubscriptionPurchaseService", program)
        self.assertIn("A verified store purchase is required", purchase_service)
        self.assertIn("VerifyGooglePlayPurchaseAsync", play_service)
        self.assertIn("ComputeObfuscatedAccountId", play_service)
        self.assertIn("PurchaseSubscriptionAsync()", onboarding)
        self.assertIn("RestorePurchasesAsync()", onboarding)
        self.assertNotIn("ActivateTestPlanAsync(CurrentSelection())", play_service)

    def test_startup_sign_out_failure_keeps_session_gate_locked(self):
        app = (ROOT / "src/FamilyOS.Maui/App.xaml.cs").read_text(encoding="utf-8")
        handler = app.split('signIn.Clicked += async', 1)[1].split('gate.Loaded +=', 1)[0]
        failure = handler.split('STARTUP local sign-out failed', 1)[1]

        self.assertIn("FamilyOS remains locked", failure)
        self.assertIn("Retry sign out", failure)
        self.assertIn("return;", failure)
        self.assertLess(failure.index("return;"), failure.index("_offlineStore.ClearScope()")
                        if "_offlineStore.ClearScope()" in failure else len(failure))

    def test_push_cleanup_failure_cannot_skip_local_sign_out(self):
        app = (ROOT / "src/FamilyOS.Maui/App.xaml.cs").read_text(encoding="utf-8")
        unlock_page = (ROOT / "src/FamilyOS.Maui/Pages/AppUnlockPage.cs").read_text(encoding="utf-8")
        handler = app.split("page.SignOutRequested += async", 1)[1].split("return page;", 1)[0]

        self.assertLess(handler.index("_pushRegistration.StopAsync()"), handler.index("_auth.SignOutAsync()"))
        self.assertIn("APP_LOCK push unregistration failed during sign-out", handler)
        self.assertIn("APP_LOCK local sign-out failed", handler)
        self.assertIn("ShowSignOutFailure", handler)
        self.assertIn("FamilyOS will remain locked", unlock_page)

    def test_explicit_sign_out_failure_does_not_offer_unlock_path(self):
        unlock_page = (ROOT / "src/FamilyOS.Maui/Pages/AppUnlockPage.cs").read_text(encoding="utf-8")
        handler = unlock_page.split("public void ShowSignOutFailure()", 1)[1].split("protected override", 1)[0]

        self.assertIn('_unlock.IsVisible = false;', handler)
        self.assertIn('_unlock.IsEnabled = false;', handler)
        self.assertIn('_signOut.Text = "Retry sign out";', handler)
        self.assertIn('_signOut.IsEnabled = true;', handler)

    def test_sign_out_intent_persists_across_process_restart(self):
        app = (ROOT / "src/FamilyOS.Maui/App.xaml.cs").read_text(encoding="utf-8")

        self.assertIn('private const string SignOutRequiredPreferenceKey = "familyos.auth.signout-required";', app)
        self.assertIn("Preferences.Default.Get(SignOutRequiredPreferenceKey, false)", app)
        self.assertIn("Preferences.Default.Set(SignOutRequiredPreferenceKey, required)", app)
        self.assertIn("SetSignOutRequired(true);", app)
        verifier = (ROOT / "src/FamilyOS.Maui/Services/StartupSessionVerifier.cs").read_text(encoding="utf-8")
        self.assertIn("if (outcome.SignOutIntentSatisfied)", app)
        self.assertIn("_signOutRequired,", app)
        self.assertIn("SignOutIntentSatisfied: !hasSession && signOutRequired", verifier)
        self.assertIn("if (hasSession && !signOutRequired)", verifier)
        self.assertIn("STARTUP sign-out intent restored; skipping household context", verifier)
        self.assertIn('signIn.Text = _signOutRequired ? "Retry sign out" : "Return to sign in";', app)

    def test_sign_out_resets_household_onboarding_and_clears_debug_plan(self):
        onboarding = (ROOT / "src/FamilyOS.Maui/Pages/OnboardingPage.cs").read_text(encoding="utf-8")
        purchase = (ROOT / "src/FamilyOS.Maui/Services/SubscriptionPurchaseService.cs").read_text(encoding="utf-8")
        app = (ROOT / "src/FamilyOS.Maui/App.xaml.cs").read_text(encoding="utf-8")

        reset = onboarding.split("public async Task ResetForSignedOutAsync()", 1)[1].split("private async Task SignInAsync()", 1)[0]
        demo = purchase.split("public sealed class DemoSubscriptionPurchaseService", 1)[1].split("public sealed class BillingNotConfiguredSubscriptionPurchaseService", 1)[0]

        self.assertIn("await _subscriptions.ClearTestPlanAsync();", reset)
        self.assertIn("_householdCreated = false;", reset)
        self.assertIn("_billingCadence.SelectedIndex = 0;", reset)
        self.assertIn("_legalAcceptance.IsChecked = false;", reset)
        self.assertIn("_pricingOptions = null;", reset)
        self.assertIn("_currentInvite = null;", reset)
        self.assertIn("_activePlan = null;", demo)
        self.assertNotIn("Preferences.", demo)
        self.assertEqual(4, app.count("await _onboarding.ResetForSignedOutAsync();"))

    def test_expired_refresh_clears_tokens_without_launching_interactive_logout(self):
        auth = (ROOT / "src/FamilyOS.Maui/Services/KeycloakAuthService.cs").read_text(encoding="utf-8")
        refresh = auth.split("private async Task<string?> RefreshAccessTokenAsync", 1)[1].split("private async Task<TokenResponse>", 1)[0]
        sign_out = auth.split("public async Task SignOutAsync()", 1)[1].split("private async Task<string?> RefreshAccessTokenAsync", 1)[0]

        self.assertIn("ClearLocalTokens();", refresh)
        self.assertNotIn("await SignOutAsync();", refresh)
        self.assertIn("Never launch the browser logout flow", refresh)
        self.assertIn("await _refreshGate.WaitAsync();", sign_out)
        self.assertIn("_refreshGate.Release();", sign_out)
        self.assertIn("private static void ClearLocalTokens()", auth)

    def test_identity_provider_errors_are_mapped_to_safe_sign_in_messages(self):
        auth = (ROOT / "src/FamilyOS.Maui/Services/KeycloakAuthService.cs").read_text(encoding="utf-8")
        callback = (ROOT / "src/FamilyOS.Maui/Services/AuthCallbackValidator.cs").read_text(encoding="utf-8")
        onboarding = (ROOT / "src/FamilyOS.Maui/Pages/OnboardingPage.cs").read_text(encoding="utf-8")

        self.assertIn('if (hasProviderError)', auth)
        self.assertIn("AuthCallbackValidator.GetAuthorizationCode(", auth)
        self.assertIn('CancelledMessage = "Sign-in was cancelled. No account changes were made."', callback)
        self.assertIn('"access_denied" => CancelledMessage', callback)
        self.assertIn('"login_required" or "interaction_required"', callback)
        self.assertIn('"temporarily_unavailable" or "server_error"', callback)
        self.assertIn("details_omitted=true", auth)
        self.assertIn("provider_error_present={hasProviderError}", auth)
        self.assertNotIn("error={providerError}", auth)
        self.assertIn("public sealed class AuthenticationFlowException : Exception", callback)
        self.assertIn("catch (AuthenticationFlowException ex)", onboarding)
        self.assertNotIn("error_description", auth)
        self.assertNotIn("error_description", callback)

    def test_interrupted_household_creation_reconciles_before_retry(self):
        onboarding = (ROOT / "src/FamilyOS.Maui/Pages/OnboardingPage.cs").read_text(encoding="utf-8")

        self.assertIn("private readonly MeApiClient _meApi;", onboarding)
        self.assertIn("var me = await _meApi.GetAsync();", onboarding)
        self.assertIn("if (!me.HasHousehold)", onboarding)
        self.assertIn("AUTH household creation recovered from /api/me; duplicate create prevented", onboarding)
        self.assertIn("await TryRecoverCreatedHouseholdAsync()", onboarding)
        self.assertIn("Household creation was interrupted. Check your connection; you can safely try again.", onboarding)

    def test_household_without_entitlement_resumes_subscription_screen(self):
        program = (ROOT / "src/FamilyOS.Api/Program.cs").read_text(encoding="utf-8")
        app = (ROOT / "src/FamilyOS.Maui/App.xaml.cs").read_text(encoding="utf-8")
        onboarding = (ROOT / "src/FamilyOS.Maui/Pages/OnboardingPage.cs").read_text(encoding="utf-8")

        self.assertIn("HasHousehold = current.FamilyId.HasValue", program)
        self.assertIn("HasCoreEntitlement = hasCoreEntitlement", program)
        self.assertIn('x.EntitlementKey == "core"', program)
        self.assertIn('x.Status == "Active"', program)
        self.assertIn("x.ValidUntilUtc > now", program)
        verifier = (ROOT / "src/FamilyOS.Maui/Services/StartupSessionVerifier.cs").read_text(encoding="utf-8")
        self.assertIn("StartupRouteResolver.ResolveAccountAccess(", verifier)
        self.assertIn("AccountAccessRoute.SubscriptionRequired", verifier)
        self.assertIn("_requiresSubscription = outcome.RequiresSubscription;", app)
        self.assertIn("EnterHouseholdIfServerConfirmedAccess(account, \"sign-in\")", onboarding)
        self.assertIn("reconciler.ReconcileAsync(current.FamilyId.Value, ct)", program)
        self.assertIn("_onboarding.ShowSubscriptionRequired();", app)
        self.assertIn("public void ShowSubscriptionRequired()", onboarding)
        self.assertIn("_subscriptionCard!.IsVisible = true;", onboarding)

    def test_household_is_created_before_subscription_activation(self):
        onboarding = (ROOT / "src/FamilyOS.Maui/Pages/OnboardingPage.cs").read_text(encoding="utf-8")
        create = onboarding.split("private async Task CreateHouseholdAsync()", 1)[1].split("public void SetPendingInviteCode", 1)[0]
        activate = onboarding.split("private async Task ActivateTestPlanAsync()", 1)[1].split("private async Task ContinueAfterSubscriptionAsync", 1)[0]

        self.assertIn("_continueToSubscription.Clicked += async (_, _) => await CreateHouseholdAsync();", onboarding)
        self.assertIn("_householdCreated = true;", create)
        self.assertIn("_subscriptionCard!.IsVisible = true;", create)
        self.assertIn("if (_busy || !_signedIn || !_householdCreated) return;", activate)
        self.assertIn("Continue to FamilyOS", activate)

    def test_production_billing_gate_enforces_server_owned_entitlements(self):
        middleware = (ROOT / "src/FamilyOS.Api/Middleware/BillingNotConfiguredAccessMiddleware.cs").read_text(encoding="utf-8")

        self.assertIn("var isHouseholdCreation = HttpMethods.IsPost(context.Request.Method)", middleware)
        self.assertIn('path.Equals("/api/family", StringComparison.OrdinalIgnoreCase)', middleware)
        self.assertIn("isOwnerConfirmedFamilyReset", middleware)
        self.assertIn('path.Equals("/api/family/reset", StringComparison.OrdinalIgnoreCase)', middleware)
        self.assertIn("isBillingCatalogRead", middleware)
        self.assertIn('path.Equals("/api/billing/google-play/catalog", StringComparison.OrdinalIgnoreCase)', middleware)
        self.assertIn("if (isIdentityBootstrap || isHouseholdCreation || isOwnerConfirmedFamilyReset\n            || isPurchaseVerification || isBillingCatalogRead", middleware)
        self.assertIn("FamilyEntitlements", middleware)
        self.assertIn('x.EntitlementKey == "core"', middleware)
        self.assertIn('x.Status == "Active"', middleware)
        self.assertIn("x.ValidUntilUtc > now", middleware)
        self.assertIn("GetRequiredModuleEntitlement(path)", middleware)
        self.assertIn('return "finance";', middleware)
        self.assertIn('return "location";', middleware)
        self.assertIn("GetInviteAcceptanceCode(path)", middleware)
        self.assertIn("db.FamilyInvites", middleware)
        self.assertIn("targetHouseholdHasCore", middleware)
        self.assertIn("if (!isApiRequest && !isRealtimeRequest && !isAvatarRequest)", middleware)

    def test_release_billing_gate_exposes_context_only_after_verified_entitlement(self):
        program = (ROOT / "src/FamilyOS.Api/Program.cs").read_text(encoding="utf-8")

        self.assertIn("var householdAccessAvailable = HouseholdCreationBillingPolicy.CanAccessPaidHouseholdWithoutVerifiedEntitlement(environment.EnvironmentName, configuration)", program)
        self.assertIn("HasHousehold = current.FamilyId.HasValue", program)
        self.assertIn("HasCoreEntitlement = hasCoreEntitlement", program)
        self.assertIn('x.EntitlementKey == "core"', program)
        self.assertIn('x.Status == "Active"', program)
        self.assertIn("var hasHouseholdAccess = householdAccessAvailable || hasCoreEntitlement", program)
        self.assertIn("FamilyId = hasHouseholdAccess ? current.FamilyId : null", program)
        self.assertIn("MemberId = hasHouseholdAccess ? current.MemberId : null", program)
        self.assertIn("Role = hasHouseholdAccess ? current.Role?.ToString() : null", program)

    def test_referral_redemption_finishes_onboarding_and_membership_layout_is_responsive(self):
        program = (ROOT / "src/FamilyOS.Api/Program.cs").read_text(encoding="utf-8")
        onboarding = (ROOT / "src/FamilyOS.Maui/Pages/OnboardingPage.cs").read_text(encoding="utf-8")
        finish = onboarding.split("private async Task FinishAsync", 1)[1].split("private void ShowChoiceStep", 1)[0]
        redeem = onboarding.split("private async Task RedeemReferralCodeAsync()", 1)[1].split("private async Task PurchaseSubscriptionAsync", 1)[0]

        self.assertIn("HouseholdReady?.Invoke(this, EventArgs.Empty);", finish)
        self.assertNotIn("Shell.Current.GoToAsync", finish)
        self.assertIn("redemption.LifetimeFullAccess", redeem)
        self.assertIn("account.FamilyId.HasValue && account.MemberId.HasValue", redeem)
        self.assertIn("var hasHouseholdAccess = householdAccessAvailable || hasCoreEntitlement", program)
        self.assertIn("StrokeThickness = 0", onboarding)
        self.assertIn("InputField(_referralCode), _redeemReferralCode", onboarding)
        self.assertNotIn("new HorizontalStackLayout { Spacing = 8, Children = { _referralCode, _redeemReferralCode } }", onboarding)

    def test_sign_out_only_lock_survives_background_resume(self):
        app = (ROOT / "src/FamilyOS.Maui/App.xaml.cs").read_text(encoding="utf-8")
        unlock_page = (ROOT / "src/FamilyOS.Maui/Pages/AppUnlockPage.cs").read_text(encoding="utf-8")

        self.assertIn("private bool _signOutRequired;", app)
        self.assertIn("if (_signOutRequired)", app)
        self.assertIn("_signOutRequired = true;", app)
        self.assertIn("SetSignOutRequired(false);", app)
        self.assertIn("if (_attemptInProgress || _signOutOnly)", unlock_page)
        self.assertIn("_signOutOnly = true;", unlock_page)

    def test_keycloak_entrypoint_has_retry_verify_and_existing_realm_security_apply(self):
        entrypoint = ROOT / "docker/keycloak/entrypoint.sh"
        script = entrypoint.read_text(encoding="utf-8")

        self.assertIn("KEYCLOAK_SMTP_ATTEMPTS", script)
        self.assertNotIn(r"\${", script)
        self.assertIn('KC_HOME="${KC_HOME:-/opt/keycloak}"', script)
        self.assertIn("SMTP configuration verified", script)
        self.assertIn("grep -Fq '\"host\"'", script)
        self.assertIn("grep -Fq \"$SMTP_HOST\"", script)
        self.assertIn("FATAL: refusing to run Keycloak", script)
        self.assertIn("apply_auth_security_defaults", script)
        self.assertIn("directAccessGrantsEnabled=true", script)
        self.assertNotIn("directAccessGrantsEnabled=false", script)
        self.assertIn("passwordPolicy=length(12) and upperCase(1) and lowerCase(1) and digits(1)", script)
        self.assertIn("apply_registration_service_account", script)
        self.assertIn("manage-users", script)
        self.assertIn("otpPolicyType=totp", script)
        self.assertIn("verifyEmail=true", script)

        syntax = subprocess.run(
            ["bash", "-n", str(entrypoint)],
            check=False,
            capture_output=True,
            text=True,
        )
        self.assertEqual(0, syntax.returncode, syntax.stderr)


if __name__ == "__main__":
    unittest.main()

