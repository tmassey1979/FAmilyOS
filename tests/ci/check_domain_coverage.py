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

    weighted_coverage = 0.0
    total_weight = 0
    for package in domain_packages:
        line_rate = package.get("line-rate")
        if line_rate is None:
            raise ValueError(
                f"Missing line-rate for {package.get('name', '<unnamed>')}"
            )
        try:
            rate = float(line_rate)
            weight = int(package.get("lines-valid", "0"))
        except (TypeError, ValueError) as error:
            raise ValueError(
                f"Invalid line coverage counters for {package.get('name', '<unnamed>')}"
            ) from error

        # Coverlet's Cobertura output records line-rate at package level.
        # Use lines-valid as the weight when available; otherwise count
        # instrumented class lines to avoid an unweighted package average.
        if weight <= 0:
            weight = len(package.findall(".//class/lines/line"))
        if weight <= 0:
            raise ValueError(
                f"No instrumented lines for {package.get('name', '<unnamed>')}"
            )
        if not 0.0 <= rate <= 1.0:
            raise ValueError(
                f"Invalid line-rate for {package.get('name', '<unnamed>')}"
            )
        weighted_coverage += rate * weight
        total_weight += weight

    if total_weight <= 0:
        raise ValueError("FamilyOS.Domain coverage report contains no valid lines")
    return weighted_coverage * 100.0 / total_weight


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
