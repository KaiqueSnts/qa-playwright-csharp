# Bug Reports & Evidence

Three intentional defects in the public [SauceDemo](https://www.saucedemo.com/) training application. Each report compares `problem_user` with `standard_user` and links the reproduction steps, the NUnit scenario, and the evidence. Severity and priority reflect the potential impact in a real storefront.

## Defect traceability matrix

| Bug ID | Test case | Automated test | Evidence | Severity | Priority | Status |
| --- | --- | --- | --- | --- | --- | --- |
| [BUG-001](BUG-001.md) | Enter checkout details and continue | [`BUG001_EnteringLastNameShouldNotOverwriteFirstNameOrBlockCheckout`](../../QaPlaywrightCsharp.Tests/Tests/Web/KnownDefectTest.cs#L24) | [Expected](evidence/BUG-001/expected.png) · [Observed](evidence/BUG-001/observed.png) · [JSON](evidence/BUG-001/result.sanitized.json) | High | High | Confirmed — Known Demo Defect |
| [BUG-002](BUG-002.md) | Open the Backpack from the inventory | [`BUG002_BackpackLinkShouldOpenBackpackDetails`](../../QaPlaywrightCsharp.Tests/Tests/Web/KnownDefectTest.cs#L30) | [Expected](evidence/BUG-002/expected.png) · [Observed](evidence/BUG-002/observed.png) · [JSON](evidence/BUG-002/result.sanitized.json) | High | High | Confirmed — Known Demo Defect |
| [BUG-003](BUG-003.md) | Add the Fleece Jacket with one Backpack in the cart | [`BUG003_FleeceJacketShouldBeAddedToCart`](../../QaPlaywrightCsharp.Tests/Tests/Web/KnownDefectTest.cs#L36) | [Expected](evidence/BUG-003/expected.png) · [Observed](evidence/BUG-003/observed.png) · [JSON](evidence/BUG-003/result.sanitized.json) | Medium | High | Confirmed — Known Demo Defect |

## Run the reproductions

From the repository root:

```powershell
dotnet test QaPlaywrightCsharp.slnx --filter "TestCategory=KnownDefect"
```

The same branch contains 28 regression tests, selected with `TestCategory=Regression`. The three `KnownDefect` cases require explicit selection. A result of `Reproduced` fails the test because the intended behavior is still broken. `NotReproduced` passes when both accounts meet the expectation. `UnexpectedFailure` fails when the control, execution, or evidence collection fails, or when the observed behavior differs from both the expectation and the known defect.

## Evidence and scope

The three exploratory attempts per account ran on December 10, 2026 in São Paulo. The completed automation run used Chromium `158.0.8127.18` on Windows at 23:16 on December 10, 2026 (UTC−03:00). The JSON extracts retain the original instants with their recorded UTC offsets and the source run ID `20261211T021650406Z_34b56975f6e640869cb7689f3ac0ebab`.

Each case includes two unchanged screenshots from that run and an allowlisted JSON extract with the classification, timing, browser, and observed application state. Checkout inputs are masked in the screenshot. The extracts omit raw diagnostics and private artifact paths. The original logs repeat the classification and metadata already represented in the extracts.

All six original WebM recordings in the completed run were decoded to the last frame locally. Raw videos and traces remain in local storage and are excluded from this portfolio. The earlier automation attempt stopped at an overly strict inventory HTTP status check and was classified `UnexpectedFailure`. It contributes no application reproduction to the frequency counts.

[Project README](../../README.md#bug-reports--evidence)
