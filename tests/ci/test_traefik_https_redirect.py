import unittest
from pathlib import Path


REPOSITORY_ROOT = Path(__file__).resolve().parents[2]
ROUTES = REPOSITORY_ROOT / "deploy" / "traefik" / "dynamic" / "routes.yml"
MIDDLEWARES = REPOSITORY_ROOT / "deploy" / "traefik" / "dynamic" / "middlewares.yml"


class TraefikHttpsRedirectTests(unittest.TestCase):
    def test_every_public_http_application_router_redirects_to_https(self):
        routes = ROUTES.read_text(encoding="utf-8")
        for router in ("familyos-api-http", "keycloak-http", "grafana-http", "portainer-http"):
            with self.subTest(router=router):
                section = routes.split(f"    {router}:", 1)[1].split("\n    ", 1)[0]
                self.assertIn("- web", section)
                self.assertIn("https-redirect@file", section)
                self.assertIn("service:", section)

    def test_https_redirect_is_permanent(self):
        middlewares = MIDDLEWARES.read_text(encoding="utf-8")
        section = middlewares.split("    https-redirect:", 1)[1].split("\n    #", 1)[0]
        self.assertIn("redirectScheme:", section)
        self.assertIn("scheme: https", section)
        self.assertIn("permanent: true", section)


if __name__ == "__main__":
    unittest.main()
