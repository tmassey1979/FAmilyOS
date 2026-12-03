import argparse
import pathlib
import sys
import xml.etree.ElementTree as ET


def calculate_domain_coverage(report_path):
    report = pathlib.Path(report_path)
    if not report.is_file():
        raise ValueError(f"Coverage report not found: {report}")

    root = ET.parse(report).getroot()
    domain_packages = [
        package
        for package in root.findall(".//package")
        if "FamilyOS.Domain" in (package.get("name") or "")
    ]
    if not domain_packages:
        raise ValueError("No FamilyOS.Domain coverage packages found")

    covered = 0
    valid = 0
    for package in domain_packages:
        try:
            covered += int(package.attrib["lines-covered"])
            valid += int(package.attrib["lines-valid"])
        except (KeyError, TypeError, ValueError) as error:
            raise ValueError(
                f"Invalid line coverage counters for {package.get('name', '<unnamed>')}"
            ) from error

    if valid <= 0:
        raise ValueError("FamilyOS.Domain coverage report contains no valid lines")
    return covered * 100.0 / valid


def main(argv=None):
    parser = argparse.ArgumentParser(description="Enforce the FamilyOS.Domain line coverage floor.")
    parser.add_argument("--report", required=True, type=pathlib.Path)
    parser.add_argument("--minimum", required=True, type=float)
    args = parser.parse_args(argv)

    if not 0 <= args.minimum <= 100:
        parser.error("--minimum must be between 0 and 100")

    try:
        percentage = calculate_domain_coverage(args.report)
    except (OSError, ET.ParseError, ValueError) as error:
        print(f"::error::{error}", file=sys.stderr)
        return 1

    print(f"FamilyOS.Domain line coverage: {percentage:.1f}% (minimum: {args.minimum:.1f}%)")
    if percentage + 1e-6 < args.minimum:
        print("::error::Domain line coverage is below the enforced minimum.", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
