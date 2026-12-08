# FitTrack Developer Documentation

## 1. Structure

```
Intro-to-Mobile-Dev/
  FitTrack/FitTrack/        MAUI app (MVVM)
  FitTrack.Api/             ASP.NET Core API (.NET 10)
  FitTrack.Tests/           xUnit tests (API + offline logic)
  postman/                  Postman collection for the auth rules
  docs/                     this documentation, proposal, test scenarios, video script
```

### MAUI app (`FitTrack/FitTrack`)
| Folder | Role |
|---|---|
| `Models` | Plain data (`Workout`, `Meal`, `FitnessGoal`). `Workout.HasPhoto` comes from the API and is not stored locally (`[Ignore]`). |
| `Views` | XAML pages. Only bind to their ViewModel. `PendingSyncPage` is new. |
| `ViewModels` | Screen logic with CommunityToolkit.Mvvm. `WorkoutDetailViewModel` (photo + save), `WorkoutLogViewModel` (list + pending banner), `PendingSyncViewModel`. |
| `Services/Api` | Typed `HttpClient` (`WorkoutApiClient`), `ApiResult` (errors are data), token handler, login service. |
| `Services/Offline` | The offline workflow with no MAUI types: `OfflineSyncService`, `PendingWorkout`, `IPendingStore`, `IPendingPhotoFiles`. |
| `Services/Local` | SQLite implementations: `SqlitePendingStore`, `AppDataPendingPhotoFiles` (plus the meal and goal repositories). |
| `Services` | `MediaPickerPhotoService` (camera/gallery), `ShellAppNavigator`. |

### API (`FitTrack.Api`)
| Folder | Role |
|---|---|
| `Controllers` | `WorkoutsController`, `WorkoutPhotosController`, `AuthController`. Read the request, call a service once, return a status code. |
| `Services` | `WorkoutService` (business rule), `WorkoutPhotoService` (photo rules), shared `WorkoutWriteLock`. |
| `Photos` | `PhotoValidator` (file signature, size), `IPhotoStorage` / `FilePhotoStorage` (files on disk). |
| `Repositories`, `Data`, `Migrations` | JSON or SQL Server storage behind `IWorkoutRepository`. |

## 2. Data flow

### Save a new workout (online and offline)
```mermaid
sequenceDiagram
    participant U as User
    participant VM as WorkoutDetailViewModel
    participant S as OfflineSyncService
    participant API as FitTrack.Api
    participant Q as SQLite queue
    U->>VM: Save
    VM->>S: CreateAsync(workout, photoPath)
    S->>API: POST /api/workouts (bearer token)
    alt API answers 201
        S->>API: PUT /api/workouts/{id}/photo
        S-->>VM: Saved
    else API unreachable
        S->>Q: store workout + private photo copy
        S-->>VM: Queued (user told it is on this device)
    else 400 / 409
        S-->>VM: Rejected (reason shown on the form)
    else 401
        S-->>VM: Unauthorized (go to login)
    end
```

### Pending sync
```mermaid
flowchart TD
    A[Retry] --> B{ServerId set?}
    B -- no --> C[POST workout]
    C -->|network error| X1[stop: Unreachable, keep]
    C -->|401| X2[stop: NeedsLogin, keep]
    C -->|4xx| R[mark Rejected + reason, keep]
    C -->|5xx / 429| W[stay Waiting, keep]
    C -->|201| D[save ServerId]
    B -- yes --> E
    D --> E{has photo?}
    E -- yes --> F[PUT photo]
    F -->|network / 401| X1
    F -->|5xx / 429| W
    F -->|ok or refused| G[remove item + photo copy]
    E -- no --> G
```

### Authentication
```mermaid
sequenceDiagram
    participant App
    participant API
    App->>API: POST /api/auth/login
    API-->>App: JWT (kept in SecureStorage)
    App->>API: POST/PUT/DELETE + Authorization: Bearer
    API-->>App: 2xx, or 401 if missing/expired
    Note over App: 401 clears the token and opens the login page
    App->>API: GET (workouts, photos) with no token needed
```

## 3. Key components

- **`OfflineSyncService`**: the whole offline workflow (queue on network failure only, retry, discard). It uses interfaces, so unit tests run it with fakes.
- **Idempotent retry**: each queue item stores the `ServerId` once the API created the workout. A retry after a failed photo upload sends only the photo.
- **`MediaPickerPhotoService`**: checks camera support, requests permission, copies the picked photo into the app cache, and turns every failure into a result with a message (no camera, permission denied, cancelled, other).
- **`WorkoutPhotoService` (API)**: checks size and real image type, saves a new file, updates the workout, then deletes the old file, all under the same lock the duplicate rule uses. A failed save removes its orphan file.
- **Photo API**: `GET /api/workouts/{id}/photo` (public, 404 if none), `PUT` (auth, multipart field `file`; 204, 400 empty or not an image, 404, 413 over 5 MB, 415 not JPEG/PNG), `DELETE` (auth, 204/404). Files live in `FitTrack.Api/Data/photos` (git-ignored; override with `Photos:Directory`).
- **Duplicate rule**: one workout per type per day; service lock plus a unique SQL index.

## 4. Error handling summary

| Situation | Where handled | What the user sees |
|---|---|---|
| Camera permission denied | `MediaPickerPhotoService` | Message under the photo, gallery still works |
| No camera | `MediaPickerPhotoService` | Message under the photo |
| Photo not an image / too large | API 400/413/415 | Message, workout still saved |
| API unreachable on save | `OfflineSyncService` | "Saved on this device", item in Pending sync |
| API unreachable on retry | `OfflineSyncService` | Status line, items stay |
| Token expired | ViewModels | Login page, work kept |
| Duplicate or invalid workout | API 409/400 | Reason on the form (or on the pending item) |
