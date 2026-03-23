# Repo Impact Plan

Use this template at the start of each Jira ticket (`SCRUM-85`) to decide exactly where to run `opsxj:new` and `opsxj:archive`.

## Ticket

- Jira key: `SCRUM-85`
- Summary: `ACTUALIZACION-ValidarActividadInicioFlujoAsync`
- Coordinator change: `openspec/changes/scrum-85-actualizacion-validaractividadiniciofluj/`

## Impact Matrix

| Repo | Impacta? | Motivo | `opsxj:new` | PR | `opsxj:archive` | Estado |
|---|---|---|---|---|---|---|
| DocuArchi.Api | yes | `<definir alcance>` | pending | pending | pending | todo |
| DocuArchiCore | no | fuera de alcance | n/a | n/a | n/a | n_a |
| DocuArchiCore.Abstractions | no | fuera de alcance | n/a | n/a | n/a | n_a |
| DocuArchiCore.Web | yes | `<definir alcance>` | pending | pending | pending | todo |
| MiApp.DTOs | yes | `<definir alcance>` | pending | pending | pending | todo |
| MiApp.Services | yes | `<definir alcance>` | pending | pending | pending | todo |
| MiApp.Repository | yes | `<definir alcance>` | pending | pending | pending | todo |
| MiApp.Models | yes | `<definir alcance>` | pending | pending | pending | todo |

## Rule

- Mark impacted repos first (`Impacta?` = `yes/no`).
- Run `opsxj:new SCRUM-85` only in repos marked `yes`.
- Run `opsxj:archive SCRUM-85` only after PR is merged in that repo.
