# Test Scenarios

Run all automated tests from the repo root: `dotnet test FitTrack.Tests`

## Unit tests
| Area | Scenario | Expected |
|---|---|---|
| WorkoutService | Create, then create same type and date | Second is a duplicate |
| WorkoutService | Same type different date, different type same date | Both succeed |
| WorkoutService | 50 simultaneous identical creates | Exactly 1 succeeds, 49 duplicates |
| WorkoutService | Database unique-index violation | Reported as duplicate |
| WorkoutService | Update to a duplicate / update itself | Duplicate / allowed |
| WorkoutService | Update keeps the photo; delete removes the photo file | As stated |
| PhotoValidator | JPEG, PNG, other bytes, empty | Detected / null |
| WorkoutPhotoService | Replace photo | Old file deleted |
| WorkoutPhotoService | Not an image, empty, too large (declared and actual), unknown workout | Matching outcome |
| OfflineSyncService | Online save (with and without photo) | Saved, nothing queued |
| OfflineSyncService | API unreachable | Queued with private photo copy |
| OfflineSyncService | 400, 409, 401, 500 on save | Not queued, matching outcome |
| OfflineSyncService | Workout saved, photo upload unreachable | Only photo queued, ServerId kept |
| OfflineSyncService | Photo refused by API | Workout kept, message |
| OfflineSyncService | Sync success / still offline / login expired | Removed / kept, Unreachable / kept, NeedsLogin |
| OfflineSyncService | 409 on sync | Rejected with reason, kept until discarded |
| OfflineSyncService | 503 on sync | Stays Waiting |
| OfflineSyncService | Photo fails once, retry | Workout created only once |
| OfflineSyncService | Discard | Item and photo copy removed |

## Integration tests (API over HTTP, in memory)
| Scenario | Expected |
|---|---|
| Authentication off: write endpoints | Work without a token |
| Authentication on: GET workouts | 200 without a token |
| Authentication on: POST/PUT/DELETE without token, with garbage token | 401 |
| Wrong password | 401 |
| Login then create workout and upload photo | 201, then 204; `hasPhoto` true |

## Manual scenarios (Android emulator, API running)
| # | Steps | Expected |
|---|---|---|
| M1 | Log in, add workout, Take photo (emulator camera), Save | Workout appears with a camera icon; opening it shows the photo |
| M2 | Edit workout, Choose a photo, Save | Photo replaced |
| M3 | Edit workout, Remove, Save | Icon gone |
| M4 | Deny camera permission, tap Take photo | Message; Choose still works |
| M5 | Stop the API, add a workout with a photo, Save | "Saved on this device"; list shows "1 workout waiting to sync" |
| M6 | Start the API, open Pending sync, Retry all | Item sent, banner gone, workout with photo in the list |
| M7 | Queue two identical workouts offline, retry | One succeeds, other Rejected with the duplicate reason; Discard removes it |
| M8 | Log out, try to add a workout | Login page |
| M9 | Postman collection (auth on and off) | All green |
