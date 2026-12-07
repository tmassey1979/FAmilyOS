# Keycloak with Family OS realm pre-staged for --import-realm
# SMTP is applied at *runtime* from env (EMAIL_RESEND_API_KEY / KEYCLOAK_SMTP_*)
# — never bake API keys into this image.
FROM quay.io/keycloak/keycloak:26.0

# Bump when realm JSON or entrypoint changes so GHCR gets a new layer
ARG REALM_REV=5

USER root
COPY realm-export.json /opt/keycloak/data/import/realm-export.json
COPY entrypoint.sh /opt/keycloak/entrypoint.sh
RUN chmod +x /opt/keycloak/entrypoint.sh \
 && chown keycloak:keycloak /opt/keycloak/entrypoint.sh /opt/keycloak/data/import/realm-export.json

USER keycloak
ENTRYPOINT ["/opt/keycloak/entrypoint.sh"]
# compose still passes: start --import-realm --hostname-strict=false
CMD ["start", "--import-realm", "--hostname-strict=false"]
