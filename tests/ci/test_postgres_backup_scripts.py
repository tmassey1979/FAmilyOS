import json
from pathlib import Path
import subprocess
import unittest


ROOT = Path(__file__).resolve().parents[2]
BACKUP_DIR = ROOT / "deploy" / "backup"


class PostgresBackupScriptsTests(unittest.TestCase):
    def test_backup_and_restore_scripts_are_valid_bash(self):
        for name in ("backup-postgres.sh", "restore-verify.sh", "install-backup-schedule.sh"):
            with self.subTest(script=name):
                result = subprocess.run(
                    ["bash", "-n", str(BACKUP_DIR / name)],
                    capture_output=True,
                    text=True,
                    check=False,
                )
                self.assertEqual(result.returncode, 0, result.stderr)

    def test_backup_streams_database_dump_through_client_side_encryption(self):
        script = (BACKUP_DIR / "backup-postgres.sh").read_text(encoding="utf-8")
        self.assertIn("BACKUP_DATABASES", script)
        self.assertIn("keycloak", script)
        self.assertIn('familyos/staging/${database}/${timestamp}.dump.age', script)
        self.assertIn('familyos/daily/${database}/${timestamp}.dump.age', script)
        self.assertIn('familyos/monthly/${database}/${timestamp}.dump.age', script)
        self.assertIn("pg_dump --format=custom --no-owner --no-acl", script)
        self.assertIn('age --recipient "$BACKUP_AGE_RECIPIENT"', script)
        self.assertIn('aws s3 cp - "$staging_uri"', script)
        self.assertIn("head-object", script)
        self.assertNotIn("pg_dumpfile", script)
        self.assertNotIn("PGPASSWORD=", script)

    def test_restore_verification_uses_an_isolated_temporary_database(self):
        script = (BACKUP_DIR / "restore-verify.sh").read_text(encoding="utf-8")
        self.assertIn("--network none", script)
        self.assertIn("BACKUP_DATABASES", script)
        self.assertIn('schema="public"', script)
        self.assertIn("age --decrypt --identity", script)
        self.assertIn("pg_restore --exit-on-error --no-owner --no-acl", script)
        self.assertIn("information_schema.tables", script)
        self.assertIn('trap cleanup EXIT', script)

    def test_backup_retention_keeps_daily_and_monthly_archives_for_distinct_periods(self):
        lifecycle = (BACKUP_DIR / "s3-lifecycle.json").read_text(encoding="utf-8")
        self.assertIn('"Prefix": "familyos/staging/"', lifecycle)
        self.assertIn('"Days": 7', lifecycle)
        self.assertIn('"Prefix": "familyos/daily/"', lifecycle)
        self.assertIn('"Days": 35', lifecycle)
        self.assertIn('"Prefix": "familyos/monthly/"', lifecycle)
        self.assertIn('"Days": 400', lifecycle)
        self.assertIn('"NoncurrentVersionExpiration"', lifecycle)

    def test_lifecycle_configuration_is_valid_json(self):
        lifecycle = json.loads((BACKUP_DIR / "s3-lifecycle.json").read_text(encoding="utf-8"))
        self.assertEqual(3, len(lifecycle["Rules"]))
        self.assertEqual("Enabled", lifecycle["Rules"][0]["Status"])
        self.assertEqual("Enabled", lifecycle["Rules"][1]["Status"])

    def test_environment_template_configures_both_databases_without_credentials(self):
        env = (ROOT / "deploy" / "familyos" / ".env.example").read_text(encoding="utf-8")
        self.assertIn("BACKUP_DATABASES=familyos,keycloak", env)
        self.assertIn("BACKUP_S3_BUCKET=", env)
        self.assertIn("BACKUP_AGE_RECIPIENT=", env)
        self.assertNotIn("AWS_ACCESS_KEY_ID=", env)
        self.assertNotIn("AWS_SECRET_ACCESS_KEY=", env)

    def test_backup_installer_parses_secrets_without_executing_dotenv(self):
        installer = (BACKUP_DIR / "install-backup-schedule.sh").read_text(encoding="utf-8")
        self.assertIn("read_env_value()", installer)
        self.assertNotIn('. "$ENV_FILE"', installer)
        self.assertNotIn('source "$ENV_FILE"', installer)
        self.assertIn("EnvironmentFile=$ENV_FILE", installer)

    def test_documentation_requires_real_restore_evidence_before_p0_closure(self):
        readme = (BACKUP_DIR / "README.md").read_text(encoding="utf-8")
        self.assertIn("does not modify the production database", readme)
        self.assertIn("RPO/RTO", readme)
        self.assertIn("not considered production-ready", readme)


if __name__ == "__main__":
    unittest.main()
