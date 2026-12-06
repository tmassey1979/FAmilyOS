import pathlib
import unittest


class ApiLoggingSecurityTests(unittest.TestCase):
    def test_api_does_not_enable_http_request_or_response_body_logging(self):
        repository_root = pathlib.Path(__file__).resolve().parents[2]
        program = (repository_root / "src/FamilyOS.Api/Program.cs").read_text(encoding="utf-8")

        self.assertNotIn("AddHttpLogging", program)
        self.assertNotIn("UseHttpLogging", program)
        self.assertNotIn("HttpLoggingFields.All", program)
        self.assertNotIn("RequestBodyLogLimit", program)
        self.assertNotIn("ResponseBodyLogLimit", program)

    def test_api_retains_structured_request_metadata_logging(self):
        repository_root = pathlib.Path(__file__).resolve().parents[2]
        program = (repository_root / "src/FamilyOS.Api/Program.cs").read_text(encoding="utf-8")

        self.assertIn("UseSerilogRequestLogging", program)


if __name__ == "__main__":
    unittest.main()
