#!/usr/bin/env python3
"""Validate test results and stage only evidence eligible for a public artifact."""

from __future__ import annotations

import argparse
from datetime import datetime
import json
from pathlib import Path
import re
import sys
import os
from tempfile import TemporaryDirectory
import xml.etree.ElementTree as ET

from sanitize_trx import (
    ALLOWED_RESULT_ATTRIBUTES, descendants, safe_duration, safe_guid, safe_parse,
    safe_timestamp, sanitized_tree,
)

CLASS = "QaPlaywrightCsharp.Tests.Tests.Web.KnownDefectTest"
BUGS = {
    "BUG-001": (
        "BUG001_EnteringLastNameShouldNotOverwriteFirstNameOrBlockCheckout",
        "Entering a last name overwrites the first name and blocks checkout",
        "High", "High",
        "Both names and the postal code are retained; checkout opens the order overview.",
        "The first name becomes the last name, the last name is empty, and checkout rejects it.",
        {"firstName": "Avery", "lastName": "Example", "postalCode": "01000-000",
         "route": "/checkout-step-two.html", "error": None},
        {"firstName": "Example", "lastName": "", "postalCode": "01000-000",
         "route": "/checkout-step-one.html", "error": "Error: Last Name is required"},
    ),
    "BUG-002": (
        "BUG002_BackpackLinkShouldOpenBackpackDetails",
        "Backpack link opens Fleece Jacket details",
        "High", "High", "Backpack details at $29.99.", "Fleece Jacket details at $49.99.",
        {"name": "Sauce Labs Backpack", "price": "$29.99"},
        {"name": "Sauce Labs Fleece Jacket", "price": "$49.99"},
    ),
    "BUG-003": (
        "BUG003_FleeceJacketShouldBeAddedToCart",
        "Fleece Jacket is not added to the cart",
        "Medium", "High", "Two items in the cart, one of each.",
        "Only the Backpack is in the cart, and the badge remains 1.",
        {"badge": "2", "itemCount": 2, "backpackQuantity": "1", "fleeceQuantity": "1"},
        {"badge": "1", "itemCount": 1, "backpackQuantity": "1", "fleeceQuantity": None},
    ),
}
OUTCOMES = ("Reproduced", "NotReproduced", "UnexpectedFailure")
RUN_ID = re.compile(r"[0-9]{8}T[0-9]{9}Z_[0-9a-f]{32}")
TRX_NAMESPACE = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"
REGRESSION_METHODS = {
    "Api.BookingApiTest": (
        "GetBookings_ShouldReturnBookingIdentifiers",
        "GetMissingBooking_ShouldReturnNotFound",
        "CreateBooking_ShouldReturnCreatedBookingData",
        "CreatedBooking_ShouldBeRetrievableById",
    ),
    "Web.AdvancedE2ETest": (
        "PriceSorting_ShouldWorkInBothDirections",
        "NameSorting_ShouldWorkInBothDirections",
        "MultipleProductPurchase_ShouldCompleteWithCorrectTotals",
        "RemovingProductAndContinuingShopping_ShouldKeepCartSynchronized",
        "CartItem_ShouldPersistAcrossInventoryAndProductDetailsNavigation",
    ),
    "Web.CheckoutTest": (
        "Checkout_ShouldCompleteOrder",
        "Checkout_ShouldRequireFirstName",
        "Checkout_ShouldRequireLastName",
        "Checkout_ShouldRequirePostalCode",
        "CheckoutSummary_ShouldShowProductAndTotals",
        "CancelCheckout_ShouldReturnToCart",
    ),
    "Web.LoginTest": (
        "ValidLogin_ShouldOpenInventoryPage",
        "InvalidPassword_ShouldShowError",
        "LockedUser_ShouldShowError",
        "EmptyUsername_ShouldShowError",
        "EmptyPassword_ShouldShowError",
        "EmptyCredentials_ShouldShowUsernameRequiredError",
    ),
    "Web.CartTest": (
        "Cart_ShouldShowProductNameAndQuantity",
        "Cart_ShouldShowBothAddedProducts",
        "RemovingProduct_ShouldRemoveItAndUpdateCartCount",
        "ContinueShopping_ShouldReturnToInventory",
        "EmptyCart_ShouldHaveNoProducts",
    ),
    "Web.InventoryTest": (
        "Inventory_ShouldDisplayProducts",
        "AddingProducts_ShouldUpdateCartCount_AndOpenCart",
    ),
}
PUBLIC_TRX_FIELDS = {
    "Times": {"start", "finish"},
    "TestDefinitions": set(),
    "UnitTest": {"id", "name"},
    "TestMethod": {"className", "name"},
    "TestCategory": set(),
    "TestCategoryItem": {"TestCategory", "name"},
    "TestEntries": set(),
    "TestEntry": {"testId", "executionId"},
    "Results": set(),
    "UnitTestResult": set(ALLOWED_RESULT_ATTRIBUTES),
    "TestRun": set(),
}
PUBLIC_TRX_CHILDREN = {
    "TestRun": {"Times", "TestDefinitions", "TestEntries", "Results"},
    "TestDefinitions": {"UnitTest"},
    "UnitTest": {"TestMethod", "TestCategory"},
    "TestCategory": {"TestCategoryItem"},
    "TestEntries": {"TestEntry"},
    "Results": {"UnitTestResult"},
}


class IntegrityError(ValueError):
    def __init__(self, code, bug=None):
        self.code = code
        self.bug = bug
        super().__init__(code if bug is None else f"{bug} {code}")


def require(condition, code, bug=None):
    if not condition:
        raise IntegrityError(code, bug)


def read_json(path):
    def unique(pairs):
        result = {}
        for key, value in pairs:
            require(key not in result, "KD_JSON_DUPLICATE_PROPERTY")
            result[key] = value
        return result

    require(not path.is_symlink() and path.stat().st_size <= 64_000, "KD_JSON_FILE")
    def reject_nonfinite(_):
        raise IntegrityError("KD_JSON_NUMBER")

    data = json.loads(path.read_text(encoding="utf-8"), object_pairs_hook=unique, parse_constant=reject_nonfinite)
    require(isinstance(data, dict), "KD_JSON_OBJECT")
    return data


def read_report(run, bug):
    path = run / bug / "result.json"
    require(path.is_file(), "KD_JSON_MISSING", bug)
    data = read_json(path)
    require(data.get("bugId") == bug and data.get("runId") == run.name, "KD_JSON_IDENTITY", bug)
    require(type(data.get("durationMs")) is int and data["durationMs"] >= 0, "KD_JSON_DURATION", bug)
    require(data.get("browser") == "chromium" and isinstance(data.get("browserVersion"), str)
            and re.fullmatch(r"[0-9]+(?:\.[0-9]+){1,4}", data["browserVersion"]), "KD_JSON_BROWSER", bug)
    instant = datetime.fromisoformat(data["startedAtUtc"].replace("Z", "+00:00"))
    require(instant.utcoffset() is not None and instant.utcoffset().total_seconds() == 0,
            "KD_JSON_TIMESTAMP", bug)
    _, _, _, _, _, _, expected_state, broken_state = BUGS[bug]
    matches = []
    for key, user in (("control", "standard_user"), ("reproduction", "problem_user")):
        session = data[key]
        require(session["user"] == user and isinstance(session["errors"], list), "KD_JSON_SESSION", bug)
        observation = session["observation"]
        expected = broken = False
        if observation is not None:
            state = observation["state"]
            require(isinstance(state, dict) and state.keys() == expected_state.keys(),
                    "KD_JSON_OBSERVATION", bug)
            # Compare serialized structures to distinguish booleans from numeric values.
            state_json = json.dumps(state, sort_keys=True)
            expected = state_json == json.dumps(expected_state, sort_keys=True)
            broken = state_json == json.dumps(broken_state, sort_keys=True)
            require(observation["matchesExpected"] is expected and observation["matchesKnownDefect"] is broken,
                    "KD_JSON_STATE", bug)
        matches.append((expected and not session["errors"], broken and not session["errors"]))
    outcome = ("Reproduced" if matches[0][0] and matches[1][1] else
               "NotReproduced" if matches[0][0] and matches[1][0] else "UnexpectedFailure")
    require(data["outcome"] == outcome, "KD_JSON_CLASSIFICATION", bug)
    # Publish canonical descriptions and safe metadata, never strings from observations or raw diagnostics.
    return {key: data[key] for key in ("bugId", "runId", "durationMs", "browser", "browserVersion", "outcome")} | {
        "startedAtUtc": instant.isoformat(),
        "diagnosticCode": (
            "KD_SESSION_ERROR" if any(data[key]["errors"] for key in ("control", "reproduction")) else
            "KD_CONTROL_MISMATCH" if not matches[0][0] else
            "KD_OBSERVED_DIVERGENCE" if outcome == "UnexpectedFailure" else None
        ),
    }


def tag(name):
    return f"{{{TRX_NAMESPACE}}}{name}"


def single(parent, name):
    nodes = parent.findall(tag(name))
    require(len(nodes) == 1, "TRX_STRUCTURE")
    return nodes[0]


def read_trx(path, identities):
    require(path.is_file() and not path.is_symlink() and path.stat().st_size <= 10_000_000,
            "TRX_FILE_MISSING_OR_INVALID")
    root = safe_parse(path)
    require(root.tag == tag("TestRun") and all(
        isinstance(node.tag, str) and node.tag.startswith("{" + TRX_NAMESPACE + "}") for node in root.iter()),
        "TRX_NAMESPACE")
    # The shared sanitizer walks descendants. Reject report nodes outside their
    # canonical parents so it cannot publish anything outside this validation.
    parents = {
        "Times": "TestRun",
        "TestDefinitions": "TestRun", "UnitTest": "TestDefinitions",
        "TestMethod": "UnitTest", "TestCategory": "UnitTest", "TestCategoryItem": "TestCategory",
        "Results": "TestRun", "UnitTestResult": "Results",
        "TestEntries": "TestRun", "TestEntry": "TestEntries",
        "ResultSummary": "TestRun", "Counters": "ResultSummary",
    }
    canonical = {root}
    for parent in root.iter():
        for node in parent:
            name = node.tag.removeprefix("{" + TRX_NAMESPACE + "}")
            if name in parents:
                require(parent in canonical and parent.tag == tag(parents[name]), "TRX_NONCANONICAL_NODE")
                canonical.add(node)
    definitions = {}
    for definition in single(root, "TestDefinitions"):
        require(definition.tag == tag("UnitTest"), "TRX_STRUCTURE")
        test_id = safe_guid(definition.get("id"))
        method = single(definition, "TestMethod")
        identity = method.get("className"), method.get("name")
        require(test_id and test_id not in definitions and identity in identities
                and definition.get("name") == identity[1], "TRX_DEFINITION_IDENTITY")
        area = identity[0].split(".")[-2]
        for category in definition.findall(f"{tag('TestCategory')}/{tag('TestCategoryItem')}"):
            for attribute in ("TestCategory", "name"):
                value = category.get(attribute)
                allowed = {"KnownDefect"} if identity[0] == CLASS else {area, "Regression", "Smoke", "E2E"}
                require(value is None or value in allowed, "TRX_CATEGORY")
        definitions[test_id] = identity

    cases = {}
    pairs = set()
    execution_ids = set()
    for result in single(root, "Results"):
        require(result.tag == tag("UnitTestResult"), "TRX_STRUCTURE")
        test_id = safe_guid(result.get("testId"))
        execution_id = safe_guid(result.get("executionId"))
        require(test_id in definitions and execution_id and execution_id not in execution_ids, "TRX_RESULT_IDENTITY")
        execution_ids.add(execution_id)
        pairs.add((test_id, execution_id))
        identity = definitions[test_id]
        require(identity not in cases and result.get("testName") == identity[1], "TRX_RESULT_IDENTITY")
        require(result.get("outcome") in {"Passed", "Failed"}, "TRX_OUTCOME")
        require(safe_duration(result.get("duration")) is not None, "TRX_DURATION")
        for key in ("startTime", "endTime"):
            require(safe_timestamp(result.get(key)) is not None, "TRX_TIME")
        cases[identity] = result
    missing = identities - cases.keys()
    if identities == {(CLASS, meta[0]) for meta in BUGS.values()}:
        for bug, meta in BUGS.items():
            require((CLASS, meta[0]) not in missing, "KD_TRX_TEST_MISSING", bug)
    require(not missing and len(cases) == len(definitions), "TRX_TEST_INVENTORY")

    entries = single(root, "TestEntries")
    require(all(entry.tag == tag("TestEntry") for entry in entries), "TRX_STRUCTURE")
    entry_pairs = {(safe_guid(entry.get("testId")), safe_guid(entry.get("executionId"))) for entry in entries}
    require(len(entries) == len(pairs) and entry_pairs == pairs, "TRX_ENTRIES")
    times = single(root, "Times")
    for key in ("start", "finish"):
        require(safe_timestamp(times.get(key)) is not None, "TRX_TIME")

    result_summary = single(root, "ResultSummary")
    counters = single(result_summary, "Counters")
    passed = sum(result.get("outcome") == "Passed" for result in cases.values())
    failed = len(cases) - passed
    required = {"total": len(cases), "executed": len(cases), "passed": passed, "failed": failed}
    require(all(counters.get(k) == str(v) for k, v in required.items())
            and all(v == "0" for k, v in counters.attrib.items() if k not in required), "TRX_COUNTERS")
    require(result_summary.get("outcome") == ("Failed" if failed else "Completed"), "TRX_RUN_OUTCOME")
    return root, cases, passed, failed


def checked_public_tree(root):
    tree = sanitized_tree(root)
    for node in tree.iter():
        name = node.tag.removeprefix("{" + TRX_NAMESPACE + "}")
        require(node.tag == tag(name) and name in PUBLIC_TRX_FIELDS
                and node.attrib.keys() <= PUBLIC_TRX_FIELDS[name], "PUBLIC_TRX_FIELDS")
        require(not (node.text or "").strip() and not (node.tail or "").strip()
                and all(child.tag in {tag(n) for n in PUBLIC_TRX_CHILDREN.get(name, set())}
                        for child in node), "PUBLIC_TRX_STRUCTURE")
    return tree


def regression_identities(area):
    return {("QaPlaywrightCsharp.Tests.Tests." + class_name, method)
            for class_name, methods in REGRESSION_METHODS.items() if class_name.startswith(area + ".")
            for method in methods}


def prepare_regression(web, api, output):
    require(not output.exists() and not output.is_symlink(), "PUBLIC_OUTPUT_EXISTS")
    require(all(not path.resolve().is_relative_to(output.resolve()) for path in (web, api))
            and web.resolve() != api.resolve(), "PUBLIC_PATHS_OVERLAP")
    reports = {}
    for area, path in (("Web", web), ("Api", api)):
        root, _, passed, failed = read_trx(path, regression_identities(area))
        reports[area] = checked_public_tree(root), passed, failed

    # Stage both canonical inputs as a unit. No folder discovery and no partial artifact on validation failure.
    output.parent.mkdir(parents=True, exist_ok=True)
    with TemporaryDirectory(prefix=".regression-", dir=output.parent) as temp:
        staged = Path(temp) / "public"
        for area, (tree, _, _) in reports.items():
            area_dir = staged / area
            area_dir.mkdir(parents=True)
            write_trx(tree, area_dir / f"{area.lower()}-001.trx")
        os.rename(staged, output)
    for area, (_, passed, failed) in reports.items():
        print(f"{area}: {passed} passed, {failed} failed.")


def write_trx(tree, path):
    ET.register_namespace("", TRX_NAMESPACE)
    tree.write(path, encoding="utf-8", xml_declaration=True)


def validate_trx(trx, reports, exit_code):
    root, cases, passed, failed = read_trx(trx, {(CLASS, meta[0]) for meta in BUGS.values()})
    require(passed == sum(report["outcome"] == "NotReproduced" for report in reports),
            "KD_TRX_COUNTERS")
    require(exit_code == (1 if failed else 0), "KD_EXIT_MISMATCH")
    for report in reports:
        bug = report["bugId"]
        result = cases[CLASS, BUGS[bug][0]]
        outcome = report["outcome"]
        require(result.get("outcome") == ("Passed" if outcome == "NotReproduced" else "Failed"),
                "KD_TRX_OUTCOME", bug)
        marker = f"KnownDefect {bug} {report['runId']} {outcome}"
        stdout = descendants(result, "StdOut")
        markers = [line for node in stdout for line in (node.text or "").splitlines()
                   if line.startswith("KnownDefect ")]
        require(markers == [marker], "KD_TRX_MARKER", bug)
        if outcome != "NotReproduced":
            messages = descendants(result, "Message")
            require(any((node.text or "").lstrip().startswith(f"[{outcome}]") for node in messages),
                    "KD_TRX_FAILURE", bug)
    return checked_public_tree(root)


def summary(reports, exit_code, integrity_ok, diagnostic=None):
    by_bug = {report["bugId"]: report for report in reports}
    display_exit = exit_code if exit_code is not None else "unavailable"
    lines = [
        "## Known Defects · SauceDemo", "",
        "Dedicated reproduction run. Regression results belong to the separate Regression workflow.",
        f"NUnit exit code: `{display_exit}`. A reproduced defect remains a **Failed** NUnit result.", "",
        "| ID and title | Severity | Priority | Reproduction / NUnit | Expected | Observed | Duration | Public evidence |",
        "| --- | --- | --- | --- | --- | --- | --- | --- |",
    ]
    counts = {name: 0 for name in OUTCOMES}
    for bug, (_, title, severity, priority, expected, broken, _, _) in BUGS.items():
        record = by_bug.get(bug)
        outcome = record["outcome"] if record else "UnexpectedFailure"
        counts[outcome] += 1
        observed = {"Reproduced": broken, "NotReproduced": expected,
                    "UnexpectedFailure": "No matching, verifiable result."}[outcome]
        nunit = "Unavailable" if not record else ("Passed" if outcome == "NotReproduced" else "Failed")
        duration = f"{record['durationMs']} ms" if record else "—"
        if record and record["diagnosticCode"]:
            observed += f" ({record['diagnosticCode']})"
        evidence = "Sanitized JSON" if record else "Unavailable"
        lines.append(f"| {bug} — {title} | {severity} | {priority} | {outcome} / {nunit} | "
                     f"{expected} | {observed} | {duration} | {evidence} |")
    lines += ["", " · ".join(f"{key}: **{value}**" for key, value in counts.items())]
    if not integrity_ok:
        lines += ["", "The run failed integrity checks or reported an unexpected failure."]
    if diagnostic:
        lines += ["", f"Diagnostic: `{diagnostic}`"]
    return "\n".join(lines) + "\n"


def prepare_known(source, trx, exit_code, output):
    require(not output.exists() and not output.is_symlink(), "PUBLIC_OUTPUT_EXISTS")
    require(not source.is_symlink() and not output.resolve().is_relative_to(source.resolve())
            and not source.resolve().is_relative_to(output.resolve())
            and not trx.resolve().is_relative_to(output.resolve()), "PUBLIC_PATHS_OVERLAP")
    require(source.is_dir(), "KD_RUN_MISSING")
    runs = list(source.iterdir())
    require(len(runs) == 1 and runs[0].is_dir() and not runs[0].is_symlink()
            and RUN_ID.fullmatch(runs[0].name), "KD_RUN_INVENTORY")
    run = runs[0]
    folders = list(run.iterdir())
    for bug in BUGS:
        require((run / bug).is_dir() and not (run / bug).is_symlink(), "KD_BUG_MISSING_OR_INVALID", bug)
    require({p.name for p in folders} == BUGS.keys() and all(p.is_dir() and not p.is_symlink() for p in folders),
            "KD_BUG_INVENTORY")
    reports = []
    for bug in BUGS:
        try:
            reports.append(read_report(run, bug))
        except IntegrityError as exc:
            raise IntegrityError(exc.code, bug) from None
        except (OSError, ValueError, KeyError, TypeError, AttributeError) as exc:
            raise IntegrityError("KD_JSON_INVALID", bug) from None
    tree = validate_trx(trx, reports, exit_code)

    output.mkdir(parents=True)
    trx_dir = output / "trx" / "Other"
    trx_dir.mkdir(parents=True)
    write_trx(tree, trx_dir / "other-001.trx")

    for report in reports:
        bug = report["bugId"]
        _, _, _, _, expected, broken, _, _ = BUGS[bug]
        outcome = report["outcome"]
        report["expected"] = expected
        report["observed"] = broken if outcome == "Reproduced" else (
            expected if outcome == "NotReproduced" else "No matching, verifiable result.")
        dest = output / bug
        dest.mkdir()
        (dest / "result.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    return reports


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    modes = parser.add_subparsers(dest="mode", required=True)
    regression = modes.add_parser("regression")
    regression.add_argument("web", type=Path)
    regression.add_argument("api", type=Path)
    regression.add_argument("output", type=Path)
    known = modes.add_parser("known-defects")
    known.add_argument("--source", required=True, type=Path)
    known.add_argument("--trx", required=True, type=Path)
    known.add_argument("--exit-code-file", required=True, type=Path)
    known.add_argument("--output", required=True, type=Path)
    known.add_argument("--summary", required=True, type=Path)
    args = parser.parse_args()
    errors = (OSError, ValueError, KeyError, TypeError, AttributeError, ET.ParseError)
    if args.mode == "regression":
        try:
            prepare_regression(args.web, args.api, args.output)
            return 0
        except IntegrityError as exc:
            print(f"Regression reporting failed: {exc}", file=sys.stderr)
        except errors:
            print("Regression reporting failed: REG_REPORT_INVALID", file=sys.stderr)
        return 1

    reports = []
    exit_code = None
    ok = False
    diagnostic = None
    try:
        require(args.exit_code_file.is_file(), "KD_EXIT_MISSING")
        raw_code = args.exit_code_file.read_text(encoding="utf-8").strip()
        require(re.fullmatch(r"[0-9]{1,3}", raw_code), "KD_EXIT_INVALID")
        exit_code = int(raw_code)
        reports = prepare_known(args.source, args.trx, exit_code, args.output)
        ok = not any(report["outcome"] == "UnexpectedFailure" for report in reports)
    except IntegrityError as exc:
        diagnostic = str(exc)
    except errors:
        diagnostic = "KD_REPORT_INVALID"
    if diagnostic:
        print(f"KnownDefect integrity check failed: {diagnostic}", file=sys.stderr)
    content = summary(reports, exit_code, ok, diagnostic)
    try:
        with args.summary.open("a", encoding="utf-8") as stream:
            stream.write(content)
        if reports:
            (args.output / "summary.md").write_text(content, encoding="utf-8")
    except OSError:
        print("KnownDefect reporting failed: KD_SUMMARY_WRITE", file=sys.stderr)
        return 1
    return 0 if ok else 1


if __name__ == "__main__":
    raise SystemExit(main())
