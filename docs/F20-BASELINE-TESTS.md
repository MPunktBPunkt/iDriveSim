# Test baseline (2026-01-01, commit `0863369`)

Recorded before the strict F20 simulation update (`dotnet test iDriveSim.sln -c Release`, SDK 8.0.428).

| Project | Passed | Failed | Skipped | Total |
|---|---:|---:|---:|---:|
| iDriveSim.Transport.Tests | 8 | 0 | 0 | 8 |
| iDriveSim.Web.Tests | 39 | 0 | 0 | 39 |
| iDriveSim.Bcl.Tests | 129 | 0 | 0 | 129 |
| iDriveSim.MenuApp.Tests | 18 | 0 | 0 | 18 |
| iDriveSim.IntegrationTests | 145 | 2 | 5 | 152 |
| iDriveSim.Parity.Tests | 31 | 5 | 0 | 36 |
| iDriveSim.Core.Tests | 61 | 1 | 0 | 62 |

Known failures at baseline (unchanged by privacy work): `PhoneMenuProjectionTests` (2), several `iDriveSim.Parity.Tests`, one `HuRuntime` timeout test.

After the update, re-run the same command and amend this table in the completion report.