import pathlib
import re
import subprocess
import unittest


ROOT = pathlib.Path(__file__).resolve().parents[2]

# Historical documents may mention Expo only when explicitly marked as archived.
ARCHIVED_DOCS = {
    "FEATURE_COMMITS.md",
    "FEATURE_STORIES.md",
    "docs/FEATURE_AUDIT_2026-11-14.md",
}


def tracked_files():
    out = subprocess.run(
        ["git", "ls-files"], cwd=ROOT, check=True, capture_output=True, text=True
    ).stdout
    return [line for line in out.splitlines() if line]


class ExpoRetirementTests(unittest.TestCase):
    """#55: MAUI is the only client; the Expo app and EAS tooling stay removed."""

    def test_no_expo_app_or_eas_tooling_is_tracked(self):
        files = tracked_files()
        offenders = [
            f
            for f in files
            if f.startswith("mobile/")
            or f.startswith("scripts/eas-brand-bundle/")
            or f.endswith("eas.json")
            or f.endswith("app.json") and "mobile" in f
            or pathlib.PurePosixPath(f).name in {"package.json", "package-lock.json"}
        ]
        self.assertEqual([], offenders)

    def test_maui_brand_sources_live_in_canonical_branding_folder(self):
        for rel in (
            "branding/icon.png",
            "branding/adaptive-icon.png",
            "branding/splash-icon.png",
            "branding/brand/icon-mark-48.png",
            "branding/brand/logo-wordmark-navy.png",
            "branding/brand/logo-lockup-light.png",
        ):
            self.assertTrue((ROOT / rel).is_file(), rel)

        for script in ("scripts/expand-maui-graphics.py", "scripts/stage-maui-brand-assets.sh"):
            text = (ROOT / script).read_text(encoding="utf-8")
            self.assertNotIn("mobile/assets", text, script)
            self.assertIn("branding/", text, script)

    def test_no_live_expo_references_outside_archived_docs(self):
        pattern = re.compile(r"\bexpo\b|EXPO_|eas-cli|eas\.json|mobile/", re.IGNORECASE)
        allowed_substrings = (
            "Retired Expo",  # README retirement note
            "retired Expo",
            "legacy Expo tokens",
            "old Expo transport",
            "ExpoPushToken[",  # FCM sender skips legacy tokens stored in the database
            "retired_expo",
        )
        offenders = []
        for rel in tracked_files():
            if rel in ARCHIVED_DOCS or rel.startswith("tests/ci/test_expo_retirement"):
                continue
            path = ROOT / rel
            if path.suffix.lower() not in {".md", ".yml", ".yaml", ".py", ".sh", ".cs", ".json", ".xml", ".csproj"}:
                continue
            for number, line in enumerate(path.read_text(encoding="utf-8", errors="ignore").splitlines(), 1):
                if pattern.search(line) and not any(s in line for s in allowed_substrings):
                    offenders.append(f"{rel}:{number}: {line.strip()[:120]}")
        self.assertEqual([], offenders)

    def test_keycloak_exports_no_longer_trust_expo_redirects(self):
        for rel in ("docker/keycloak/realm-export.json", "deploy/familyos/keycloak/realm-export.json"):
            text = (ROOT / rel).read_text(encoding="utf-8")
            for retired in ("exp://", "expo.io", "expo.dev", "exp.direct"):
                self.assertNotIn(retired, text, f"{rel} still allows {retired}")
            self.assertIn('"familyos://auth"', text, rel)


if __name__ == "__main__":
    unittest.main()
