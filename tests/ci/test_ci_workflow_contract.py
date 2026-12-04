import pathlib
import unittest


ROOT = pathlib.Path(__file__).resolve().parents[2]
WORKFLOW = ROOT / ".github" / "workflows" / "ci.yml"


class CiWorkflowContractTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.workflow = WORKFLOW.read_text(encoding="utf-8")

    def test_domain_coverage_gate_is_enabled_at_measured_staged_floor(self):
        self.assertIn('DOMAIN_COVERAGE_ENFORCE: "true"', self.workflow)
        self.assertIn('DOMAIN_COVERAGE_MIN: "65"', self.workflow)
        self.assertIn("python3 tests/ci/check_domain_coverage.py", self.workflow)

    def test_missing_coverage_report_cannot_be_treated_as_success(self):
        self.assertNotIn("No cobertura file found", self.workflow)
        self.assertNotIn("No cobertura'); sys.exit(0)", self.workflow)

    def test_retired_expo_validation_is_not_a_ci_job(self):
        self.assertNotIn("mobile-typecheck:", self.workflow)
        self.assertNotIn("npm ci", self.workflow)
        self.assertNotIn("npx tsc", self.workflow)


if __name__ == "__main__":
    unittest.main()
