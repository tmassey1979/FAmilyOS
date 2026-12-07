import unittest
from pathlib import Path


REPOSITORY_ROOT = Path(__file__).resolve().parents[2]
ROUTES = REPOSITORY_ROOT / "deploy" / "traefik" / "dynamic" / "routes.yml"
MIDDLEWARES = REPOSITORY_ROOT / "deploy" / "traefik" / "dynamic" / "middlewares.yml"


def section_for(text: str, key: str) -> str:
    lines = text.splitlines()
    start = next(i for i, line in enumerate(lines) if line == f"    {key}:")
    section = []
    for line in lines[start + 1:]:
        if line.startswith("    ") and not line.startswith("      "):
            break
        section.append(line)
    return "\n".join(section)


class TraefikHttpsRedirectTests(unittest.TestCase):
    def test_every_public_http_application_router_redirects_to_https(self):
        routes = ROUTES.read_text(encoding="utf-8")
        for router in ("familyos-api-http", "keycloak-http", "grafana-http", "portainer-http"):
            with self.subTest(router=router):
                section = section_for(routes, router)
                self.assertIn("- web", section)
                self.assertIn("https-redirect@file", section)
                self.assertIn("service:", section)

    def test_public_api_router_hides_metrics_and_detailed_readiness(self):
        routes = ROUTES.read_text(encoding="utf-8")
        section = section_for(routes, "familyos-api-private-endpoints")
        self.assertIn("PathPrefix(`/metrics`)", section)
        self.assertIn("PathPrefix(`/health/ready`)", section)
        self.assertIn("priority: 100", section)
        self.assertIn("hide-internal-api-endpoints@file", section)

    def test_edge_middleware_rewrites_private_paths_to_an_unmapped_path(self):
        middlewares = MIDDLEWARES.read_text(encoding="utf-8")
        section = section_for(middlewares, "hide-internal-api-endpoints")
        self.assertIn("replacePath:", section)
        self.assertIn("path: /__familyos_internal_endpoint_not_exposed", section)

    def test_https_redirect_is_permanent(self):
        middlewares = MIDDLEWARES.read_text(encoding="utf-8")
        section = section_for(middlewares, "https-redirect")
        self.assertIn("redirectScheme:", section)
        self.assertIn("scheme: https", section)
        self.assertIn("permanent: true", section)


if __name__ == "__main__":
    unittest.main()
