# SCRUM-271 CI Validation

This file records a harmless satellite repository change used to validate that the multi-repo backend workflow runs from a `pull_request` event.

Expected validation:

- `MULTIREPO_READ_TOKEN` is available in `MiApp.Services`.
- `DocuArchiCore` is checked out from `main`.
- `workspace:reconstruct` materializes all backend repositories.
- `MiApp.Services` is checked out at the PR SHA.
- `dotnet restore DocuArchiCore.sln` succeeds.
- `dotnet build DocuArchiCore.sln --configuration Release --no-restore` succeeds.
