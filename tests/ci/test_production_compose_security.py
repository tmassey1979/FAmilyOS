import json
import unittest
from pathlib import Path


REPOSITORY_ROOT = Path(__file__).resolve().parents[2]
PRODUCTION_COMPOSE = REPOSITORY_ROOT / "deploy" / "familyos" / "docker-compose.yml"
API_APP_SETTINGS = REPOSITORY_ROOT / "src" / "FamilyOS.Api" / "appsettings.json"


class ProductionComposeSecurityTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.compose = PRODUCTION_COMPOSE.read_text(encoding="utf-8")
        cls.app_settings = json.loads(API_APP_SETTINGS.read_text(encoding="utf-8"))

    def test_production_seed_data_is_disabled_by_default(self):
        self.assertIn("Seed__Enabled: ${SEED_ENABLED:-false}", self.compose)
        self.assertNotIn("Seed__Enabled: ${SEED_ENABLED:-true}", self.compose)

    def test_grafana_requires_an_explicit_admin_password(self):
        self.assertIn(
            "GF_SECURITY_ADMIN_PASSWORD: ${GRAFANA_ADMIN_PASSWORD:?set GRAFANA_ADMIN_PASSWORD}",
            self.compose,
        )
        self.assertNotIn("CHANGE_ME_GRAFANA", self.compose)

    def test_rabbitmq_requires_an_explicit_password(self):
        self.assertIn(
            "RABBITMQ_DEFAULT_PASS: ${RABBITMQ_PASSWORD:?set RABBITMQ_PASSWORD}",
            self.compose,
        )
        self.assertNotIn("RABBITMQ_PASSWORD:-familyos", self.compose)

    def test_production_authentication_bypass_is_disabled_by_default(self):
        self.assertIn("Auth__UseDevBypass: ${AUTH_USE_DEV_BYPASS:-false}", self.compose)

    def test_production_api_host_filter_is_restricted(self):
        self.assertIn(
            'AllowedHosts: "api.${DOMAIN};localhost;127.0.0.1"',
            self.compose,
        )
        self.assertNotIn('AllowedHosts: "*"', self.compose)

    def test_missing_trusted_proxy_network_does_not_block_gitops_compose_loading(self):
        self.assertIn(
            "ForwardedHeaders__KnownNetworks__0: ${FORWARDED_HEADERS_KNOWN_NETWORKS:-}",
            self.compose,
        )
        self.assertIn("FORWARDED_HEADERS_KNOWN_NETWORKS=", (REPOSITORY_ROOT / "deploy" / "familyos" / ".env.example").read_text(encoding="utf-8"))

    def test_base_appsettings_does_not_supply_a_production_keycloak_client(self):
        self.assertNotIn("Audience", self.app_settings.get("Keycloak", {}))

    def test_production_keycloak_client_is_explicitly_configured(self):
        self.assertIn("Keycloak__Audience: familyos-mobile", self.compose)

    def test_keycloak_smtp_credentials_are_independent_from_api_email_provider(self):
        keycloak_compose = self.compose.split("  api:", 1)[0]
        entrypoint = (REPOSITORY_ROOT / "docker" / "keycloak" / "entrypoint.sh").read_text(encoding="utf-8")
        self.assertIn("KEYCLOAK_SMTP_PASSWORD: ${KEYCLOAK_SMTP_PASSWORD:-}", keycloak_compose)
        self.assertIn("KEYCLOAK_SMTP_FROM: ${KEYCLOAK_SMTP_FROM:-", keycloak_compose)
        self.assertNotIn("EMAIL_RESEND_API_KEY", keycloak_compose)
        self.assertIn('SMTP_PASS="${KEYCLOAK_SMTP_PASSWORD:-}"', entrypoint)
        self.assertNotIn("EMAIL_RESEND_API_KEY", entrypoint)

    def test_transactional_email_logs_do_not_include_recipient_or_message_content(self):
        resend = (REPOSITORY_ROOT / "src" / "FamilyOS.Infrastructure" / "Email" / "ResendEmailSender.cs").read_text(encoding="utf-8")
        ses = (REPOSITORY_ROOT / "src" / "FamilyOS.Infrastructure" / "Email" / "SesEmailSender.cs").read_text(encoding="utf-8")
        self.assertNotIn("string.Join(",", message.To)", resend)
        self.assertNotIn("string.Join(",", message.To)", ses)
        self.assertNotIn("body={Body}", resend)

    def test_firebase_credentials_are_injected_from_portainer_environment(self):
        self.assertIn("Firebase__ProjectId: ${FIREBASE_PROJECT_ID:-familyos-65edf}", self.compose)
        self.assertIn("Firebase__ServiceAccountJsonBase64: ${FIREBASE_SERVICE_ACCOUNT_JSON_BASE64:-}", self.compose)
        self.assertNotIn("private_key", self.compose)


if __name__ == "__main__":
    unittest.main()
