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

                self.assertTrue(mobile["publicClient"])
                self.assertTrue(mobile["standardFlowEnabled"])
                self.assertFalse(mobile["directAccessGrantsEnabled"])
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

    def test_keycloak_entrypoint_has_retry_verify_and_existing_realm_security_apply(self):
        entrypoint = ROOT / "docker/keycloak/entrypoint.sh"
        script = entrypoint.read_text(encoding="utf-8")

        self.assertIn("KEYCLOAK_SMTP_ATTEMPTS", script)
        self.assertIn("SMTP configuration verified", script)
        self.assertIn("apply_auth_security_defaults", script)
        self.assertIn("directAccessGrantsEnabled=false", script)
        self.assertIn("otpPolicyType=totp", script)

        syntax = subprocess.run(
            ["bash", "-n", str(entrypoint)],
            check=False,
            capture_output=True,
            text=True,
        )
        self.assertEqual(0, syntax.returncode, syntax.stderr)


if __name__ == "__main__":
    unittest.main()
