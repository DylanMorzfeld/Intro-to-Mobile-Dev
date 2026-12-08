# Video walkthrough (5 to 8 minutes)

Narrate every step (the final requires narration of highlights). Keep the API terminal, SQL container and the emulator visible.

| Time | Show | Say |
|---|---|---|
| 0:00 | Title, repo | What FitTrack is; the two new features: workout photos and offline sync |
| 0:30 | `docker compose ps` (healthy), API log lines (SqlServer, Authentication ON) | The database and API are running; login protects writes |
| 1:15 | App: log in, add workout, take photo, save, list shows camera icon, open it | Camera feature and the API upload |
| 2:30 | Deny-permission case (or no camera) | Failure path: message, gallery still works |
| 3:00 | Stop API, add workout with photo, "saved on this device", banner | Offline queue |
| 4:00 | Start API, Pending sync, Retry all | Sync; workout and photo arrive |
| 4:45 | Rejected duplicate item with reason, Discard | Failure path and user control |
| 5:15 | Code: `OfflineSyncService`, `WorkoutPhotoService`, a ViewModel with a command | MVVM, DI, idempotent retry, validation by file signature |
| 6:30 | Terminal: `dotnet test FitTrack.Tests` all green; open `OfflineSyncTests` | The testing framework (xUnit); unit and integration tests |
| 7:15 | Postman run (optional) and README AI Use Note | Authentication still works; AI use disclosed |
