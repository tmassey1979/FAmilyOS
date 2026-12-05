# Android Auto and in-car messaging

FamilyOS uses Android's standard messaging-notification integration as the first in-car
experience. This is intentionally not a full-screen dashboard: Android Auto restricts
what third-party apps may render while driving.

## Included native capability

- A dedicated high-importance notification channel for family messages.
- Android 13+ notification permission handling.
- Android `MessagingStyle` notifications with a conversation sender and message body.
- An inline `RemoteInput` reply action. Android Auto can offer the reply affordance when
  it chooses to surface the notification as a supported messaging conversation.
- The reply receiver sends the response through the existing authenticated
  `ChatApiClient` and household chat API.

## Remaining integration work

This notification renderer is a platform bridge, not a push transport. The existing
server push sender is Expo-specific, and the MAUI app does not currently register a
native Firebase Cloud Messaging token. To receive messages reliably while the app is
backgrounded or terminated, the next step is to configure Firebase for
`com.familyos.app`, add the Android FCM registration/token lifecycle, and route
server notifications to FCM. Do not claim background delivery until that transport is
configured and tested on a physical Android Auto head unit/emulator.

Family location navigation and voice-driven task/request actions are later increments.
They must use supported Android for Cars templates/intents and must not expose unsafe
free-form controls while driving.

## Permissions

The app requests `POST_NOTIFICATIONS` on Android 13 and later. Users can deny this
permission; in that case message notifications and Android Auto presentation are
unavailable until permission is granted in Android settings.
