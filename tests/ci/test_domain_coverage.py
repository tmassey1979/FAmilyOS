import pathlib
import tempfile
import unittest

from check_domain_coverage import calculate_domain_coverage, main


class DomainCoverageGateTests(unittest.TestCase):
    def write_report(self, directory, packages):
        report = pathlib.Path(directory) / "coverage.cobertura.xml"
        report.write_text(
            "<coverage><packages>" + packages + "</packages></coverage>",
            encoding="utf-8",
        )
        return report

    def test_aggregates_domain_packages_by_covered_and_valid_lines(self):
        with tempfile.TemporaryDirectory() as directory:
            report = self.write_report(
                directory,
                '<package name="FamilyOS.Domain.Core" lines-covered="8" lines-valid="10"/>'
                '<package name="FamilyOS.Domain.Tasks" lines-covered="2" lines-valid="10"/>'
                '<package name="FamilyOS.Api" lines-covered="100" lines-valid="100"/>',
            )
            self.assertAlmostEqual(calculate_domain_coverage(report), 50.0)

    def test_missing_domain_package_fails_closed(self):
        with tempfile.TemporaryDirectory() as directory:
            report = self.write_report(
                directory,
                '<package name="FamilyOS.Api" lines-covered="100" lines-valid="100"/>',
            )
            with self.assertRaisesRegex(ValueError, "No FamilyOS.Domain coverage"):
                calculate_domain_coverage(report)

    def test_missing_report_fails_closed(self):
        with tempfile.TemporaryDirectory() as directory:
            with self.assertRaisesRegex(ValueError, "Coverage report not found"):
                calculate_domain_coverage(pathlib.Path(directory) / "missing.xml")

    def test_gate_fails_when_coverage_is_below_threshold(self):
        with tempfile.TemporaryDirectory() as directory:
            report = self.write_report(
                directory,
                '<package name="FamilyOS.Domain.Core" lines-covered="65" lines-valid="100"/>',
            )
            self.assertEqual(main(["--report", str(report), "--minimum", "65.9"]), 1)

    def test_gate_passes_when_coverage_meets_threshold(self):
        with tempfile.TemporaryDirectory() as directory:
            report = self.write_report(
                directory,
                '<package name="FamilyOS.Domain.Core" lines-covered="66" lines-valid="100"/>',
            )
            self.assertEqual(main(["--report", str(report), "--minimum", "65"]), 0)


if __name__ == "__main__":
    unittest.main()
