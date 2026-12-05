import pathlib
import re
import unittest


ROOT = pathlib.Path(__file__).resolve().parents[2]
WORKFLOW = ROOT / ".github" / "workflows" / "familyos-release.yml"


class ReleaseSigningWorkflowTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.workflow = WORKFLOW.read_text(encoding="utf-8")

    def test_release_path_fails_closed_without_permanent_keystore(self):
        self.assertIn("Release signing secrets are required", self.workflow)
        self.assertNotIn("keytool -genkeypair", self.workflow)
        self.assertNotIn("ci-ephemeral", self.workflow)
        self.assertNotIn("validate-mobile", self.workflow)

    def test_release_path_requires_approved_certificate_fingerprint(self):
        self.assertIn("ANDROID_CERT_SHA256", self.workflow)
        self.assertIn('verify --print-certs "$APK"', self.workflow)
        self.assertIn("Signer #1 certificate SHA-256 digest", self.workflow)

    def test_release_validation_runs_database_backed_api_and_infrastructure_tests(self):
        self.assertIn("tests/FamilyOS.Infrastructure.Tests/FamilyOS.Infrastructure.Tests.csproj", self.workflow)
        self.assertIn("tests/FamilyOS.Api.Tests/FamilyOS.Api.Tests.csproj", self.workflow)
        self.assertIn("Run database-backed API authorization and tenant-isolation tests", self.workflow)

    def test_release_validation_enforces_domain_coverage(self):
        self.assertIn('DOMAIN_COVERAGE_MIN: "80"', self.workflow)
        self.assertIn("Enforce domain coverage release gate", self.workflow)
        self.assertIn("tests/ci/check_domain_coverage.py", self.workflow)

    def test_publish_job_requires_release_signing_mode(self):
        match = re.search(
            r"publish-coordinated-release:\n(?P<body>.*?)(?=\n  [a-zA-Z0-9_-]+:|\Z)",
            self.workflow,
            re.DOTALL,
        )
        self.assertIsNotNone(match, "coordinated release job must exist")
        self.assertRegex(match.group("body"), r"needs\.build-android\.outputs\.signing_mode == 'release'")


if __name__ == "__main__":
    unittest.main()
