# Final Project Proposal: FitTrack (Option 1, extend the existing app)

**Option:** 1, extend an existing app.
**App:** FitTrack, a .NET MAUI fitness tracker with an ASP.NET Core API (JWT login, SQL Server in Docker).

## Feature 1: Workout photos (camera and gallery)
A workout can have one photo. On the workout form the user taps **Take photo** or **Choose**, sees a preview, and saves. The photo is uploaded to the API (`PUT /api/workouts/{id}/photo`) and shown again when the workout is opened. The list marks workouts that have a photo with a camera icon.

- **Device feature:** camera (`MediaPicker.CapturePhotoAsync`, camera permission) and gallery (`MediaPicker.PickPhotoAsync`).
- **API:** multipart upload, real image-type check (JPEG or PNG by file signature, 5 MB limit), photo files stored on the API's disk, deleted with the workout.
- **Failure paths:** camera permission denied, no camera on the device, user backs out of the camera, photo too large or not an image (API answers 413 or 415 or 400), API unreachable, login expired (401).

## Feature 2: Offline save and sync
If the API cannot be reached when the user saves a **new** workout, the workout (and a private copy of its photo) is kept in a local SQLite queue instead of being lost. The list shows "N workouts waiting to sync", which opens a **Pending sync** screen with **Retry all**, **Retry** and **Discard**.

- **Library/API:** SQLite (`sqlite-net-pcl`), HttpClient, the existing API.
- **Rules:** only network failures are queued. Validation errors and duplicates are shown on the form, not queued. A queued item remembers that its workout was already created, so a retry never creates it twice. An item the API refuses (for example a duplicate) stays in the list with the reason until the user retries or discards it.
- **Failure paths:** still offline during retry (items stay), login expired during retry (sent to login, items stay), server error (item stays waiting), rejected item (reason shown).

## Authentication
The existing JWT login stays. Photo upload and delete use the same `WorkoutWrite` policy as the other writes; viewing a photo is public like the other reads. Queued items are sent with the user's token, and an expired token sends the user to the login page.

## Testing
An xUnit project (`FitTrack.Tests`) covers the API service rules (including 50 simultaneous duplicate creates), photo validation and storage, the API over HTTP with login on and off, and the offline queue logic.
