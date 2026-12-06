# Firebase Cloud Messaging deployment

FamilyOS uses Firebase Cloud Messaging (FCM) for native push delivery. The Android app
configuration (google-services.json) is a client configuration file; it is not the
backend credential.

## Firebase project

- Project ID: familyos-65edf
- Android application ID: com.familyos.app
- Firebase Cloud Messaging API must be enabled for the project.

Create a Firebase Admin SDK service-account key from Firebase Console → Project settings
→ Service accounts. The backend needs the complete JSON key, including its private key.
Never commit this file, put it in the MAUI app, or paste it into tickets or chat.

## Portainer secret

Configure the API container with these environment variables:

- Firebase__ProjectId=familyos-65edf
- Firebase__ServiceAccountJsonBase64=<base64-encoded service-account JSON>

Generate the value locally from the downloaded JSON file:

    base64 -w 0 service-account.json

On macOS, use:

    base64 < service-account.json | tr -d '\n'

Paste the resulting single-line value into Portainer → Stacks → familyos → Environment variables
as `FIREBASE_SERVICE_ACCOUNT_JSON_BASE64`. Add `FIREBASE_PROJECT_ID` with value
`familyos-65edf` if it is not already present. Save the stack's environment variables;
then trigger a GitOps update/redeploy so the API container receives the new environment.
Do not put the value in the repository, `.env` file, or build arguments.

The API accepts the base64 environment variable so multiline private-key formatting
does not need to be escaped. It also supports Firebase__ServiceAccountJson for secret
stores that inject the JSON document directly.

## Runtime behavior

- When the service-account secret is absent, the API uses the no-op push sender; the
  notification inbox continues to work, but no remote push is delivered.
- When configured, the API authenticates with Firebase Admin SDK and sends to active
  device registrations in batches of at most 500.
- FCM UNREGISTERED responses deactivate stale device tokens. Other delivery errors
  are logged without deleting registrations.
- Existing notification preference and quiet-hours filtering remains in the notification
  persistence interceptor before the sender is invoked.

## Operational security

Restrict the Android client API key to the Android application and the APIs it needs.
If a key has been exposed outside its intended client configuration, rotate it. The
service-account private key is a separate, highly privileged credential: rotate it if
it is ever committed or disclosed. Prefer a secret manager over ordinary container
environment variables when one is available.


## Send a test notification

After an Android installation has granted notification permission and registered its FCM token
with the signed-in FamilyOS member, open **Settings → Push notifications → Send test notification**.
The authenticated POST /api/notifications/test endpoint targets only the current member's
active device registrations. It returns a clear configuration or device-registration error
instead of reporting success when push delivery is unavailable. The test bypasses quiet hours
because it is an explicit user-initiated diagnostic action.
