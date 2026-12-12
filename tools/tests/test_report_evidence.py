import copy
import json
from pathlib import Path
import shutil
import subprocess
import os
import sys
from tempfile import TemporaryDirectory
import unittest
from unittest import mock
from uuid import uuid4
import xml.etree.ElementTree as ET

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from report_evidence import (
    BUGS, CLASS, TRX_NAMESPACE, main, prepare_known, prepare_regression,
    regression_identities, summary,
)


def trx_fixture(cases):
    root = ET.Element("TestRun", xmlns=TRX_NAMESPACE, runUser="PRIVATE_MARKER")
    start = "2026-12-10T22:00:00Z"
    ET.SubElement(root, "Times", start=start, finish=start)
    definitions = ET.SubElement(root, "TestDefinitions")
    results = ET.SubElement(root, "Results")
    entries = ET.SubElement(root, "TestEntries")
    passed = 0
    for class_name, method, outcome, marker in cases:
        test_id, execution_id = str(uuid4()), str(uuid4())
        test = ET.SubElement(definitions, "UnitTest", id=test_id, name=method, storage="PRIVATE_MARKER")
        ET.SubElement(test, "TestMethod", className=class_name, name=method, codeBase="PRIVATE_MARKER")
        result = ET.SubElement(results, "UnitTestResult", testId=test_id, executionId=execution_id,
                               testName=method, outcome="Passed" if outcome == "NotReproduced" else "Failed",
                               startTime=start, endTime=start, duration="00:00:01", computerName="PRIVATE_MARKER")
        ET.SubElement(entries, "TestEntry", testId=test_id, executionId=execution_id)
        output = ET.SubElement(result, "Output")
        ET.SubElement(output, "StdOut").text = f"{marker}\nPRIVATE_MARKER"
        ET.SubElement(ET.SubElement(output, "ErrorInfo"), "Message").text = f"[{outcome}] PRIVATE_MARKER"
        passed += outcome == "NotReproduced"
    count = len(cases)
    ET.SubElement(ET.SubElement(root, "ResultSummary", outcome="Completed" if passed == count else "Failed"), "Counters", total=str(count), executed=str(count),
                  passed=str(passed), failed=str(count - passed), notExecuted="0")
    return ET.ElementTree(root)


NS = {"t": TRX_NAMESPACE}


class EvidenceTests(unittest.TestCase):
    def setUp(self):
        temp = TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.base = Path(temp.name)
        self.source = self.base / "evidence"
        self.run = self.source / ("20261211T021650406Z_" + "a" * 32)
        self.output = self.base / "public"
        self.trx = self.base / "raw.trx"

    def fixture(self, outcomes):
        cases = []
        for (bug, (method, *_, expected, broken)), outcome in zip(BUGS.items(), outcomes, strict=True):
            folder = self.run / bug
            folder.mkdir(parents=True)
            problem = broken if outcome == "Reproduced" else expected
            report = {
                "bugId": bug, "runId": self.run.name,
                "startedAtUtc": "2026-12-11T02:16:50.4058368+00:00",
                "durationMs": 405, "browser": "chromium", "browserVersion": "158.0.8127.18",
                "outcome": outcome, "reason": "raw secret fixture",
                "control": {"user": "standard_user", "errors": [],
                            "observation": {"matchesExpected": True, "matchesKnownDefect": False, "state": expected}},
                "reproduction": {"user": "problem_user",
                                 "errors": ["raw secret fixture"] if outcome == "UnexpectedFailure" else [],
                                 "observation": {"matchesExpected": outcome != "Reproduced",
                                                 "matchesKnownDefect": outcome == "Reproduced", "state": problem}},
            }
            (folder / "result.json").write_text(json.dumps(report), encoding="utf-8")
            (folder / "screenshot.png").write_bytes(b"PRIVATE_MARKER")
            (folder / "run.log").write_text("raw secret fixture", encoding="utf-8")
            (folder / "trace.zip").write_bytes(b"raw secret fixture")
            (folder / "video.webm").write_bytes(b"raw secret fixture")
            cases.append((CLASS, method, outcome, f"KnownDefect {bug} {self.run.name} {outcome}"))
        trx_fixture(cases).write(self.trx, encoding="utf-8")

    def prepare(self, exit_code=1):
        return prepare_known(self.source, self.trx, exit_code, self.output)

    def test_mixed_outcomes_and_public_allowlist(self):
        self.fixture(["Reproduced", "NotReproduced", "Reproduced"])
        results = self.prepare()
        self.assertEqual([r["outcome"] for r in results], ["Reproduced", "NotReproduced", "Reproduced"])
        files = list(self.output.rglob("*.*"))
        self.assertEqual(len(files), 4)
        for file in files:
            self.assertIn(file.suffix, {".json", ".trx"})
            self.assertNotIn(b"raw secret fixture", file.read_bytes())
            self.assertNotIn(b"PRIVATE_MARKER", file.read_bytes())
        self.assertIn("Reproduced / Failed", summary(results, 1, True))

    def test_all_expected_exit_zero(self):
        self.fixture(["NotReproduced"] * 3)
        self.assertEqual(len(self.prepare(0)), 3)

    def test_missing_bug(self):
        self.fixture(["Reproduced"] * 3)
        shutil.rmtree(self.run / "BUG-002")
        with self.assertRaisesRegex(ValueError, "KD_BUG_MISSING"):
            self.prepare()

    def test_duplicate_run(self):
        self.fixture(["Reproduced"] * 3)
        shutil.copytree(self.run, self.source / ("20261211T021650406Z_" + "b" * 32))
        with self.assertRaisesRegex(ValueError, "KD_RUN_INVENTORY"):
            self.prepare()

    def test_duplicate_bug_identity(self):
        self.fixture(["Reproduced"] * 3)
        shutil.copyfile(self.run / "BUG-001/result.json", self.run / "BUG-002/result.json")
        with self.assertRaisesRegex(ValueError, "KD_JSON_IDENTITY"):
            self.prepare()

    def test_duplicate_json_property(self):
        self.fixture(["Reproduced"] * 3)
        path = self.run / "BUG-001/result.json"
        original = path.read_text(encoding="utf-8")
        path.write_text('{"bugId": "BUG-001", ' + original[1:], encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "KD_JSON_DUPLICATE_PROPERTY"):
            self.prepare()

    def test_inconsistent_state(self):
        self.fixture(["Reproduced"] * 3)
        path = self.run / "BUG-001/result.json"
        data = json.loads(path.read_text(encoding="utf-8"))
        data["reproduction"]["observation"]["state"]["firstName"] = "Different"
        path.write_text(json.dumps(data), encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "KD_JSON_STATE"):
            self.prepare()

    def test_duplicate_trx_result(self):
        self.fixture(["Reproduced"] * 3)
        tree = ET.parse(self.trx)
        results = tree.find("t:Results", NS)
        results.append(copy.deepcopy(results[0]))
        tree.write(self.trx, encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "TRX_RESULT_IDENTITY"):
            self.prepare()

    def test_trx_outcome_disagrees(self):
        self.fixture(["Reproduced"] * 3)
        tree = ET.parse(self.trx)
        tree.find(".//t:UnitTestResult", NS).set("outcome", "Passed")
        tree.write(self.trx, encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "TRX_COUNTERS"):
            self.prepare()

    def test_trx_lacks_run_marker(self):
        self.fixture(["Reproduced"] * 3)
        tree = ET.parse(self.trx)
        tree.find(".//t:StdOut", NS).text = "unrelated output"
        tree.write(self.trx, encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "KD_TRX_MARKER"):
            self.prepare()

    def test_wrong_exit_code(self):
        self.fixture(["Reproduced"] * 3)
        with self.assertRaisesRegex(ValueError, "KD_EXIT_MISMATCH"):
            self.prepare(0)

    def test_unexpected_failure_keeps_result_but_excludes_screenshots(self):
        self.fixture(["UnexpectedFailure", "Reproduced", "Reproduced"])
        results = self.prepare()
        self.assertEqual(results[0]["outcome"], "UnexpectedFailure")
        self.assertEqual(results[0]["diagnosticCode"], "KD_SESSION_ERROR")
        self.assertFalse(list(self.output.rglob("*.png")))
        self.assertIn("UnexpectedFailure: **1**", summary(results, 1, False))

    def classify(self, exit_code=1):
        code_file = self.base / "exit-code.txt"
        code_file.write_text(str(exit_code), encoding="utf-8")
        step_summary = self.base / "step.md"
        command = ["report_evidence.py", "known-defects", "--source", str(self.source),
                   "--trx", str(self.trx), "--exit-code-file", str(code_file),
                   "--output", str(self.output), "--summary", str(step_summary)]
        with mock.patch.object(sys, "argv", command), mock.patch("sys.stderr"):
            code = main()
        return code, step_summary.read_text(encoding="utf-8")

    def test_cli_reports_unexpected_failure_and_retains_safe_diagnostics(self):
        self.fixture(["UnexpectedFailure", "NotReproduced", "Reproduced"])
        code, step = self.classify()
        self.assertEqual(code, 1)
        self.assertIn("UnexpectedFailure: **1**", step)
        self.assertEqual(step, (self.output / "summary.md").read_text(encoding="utf-8"))

    def test_cli_rejects_missing_trx_without_staging_public_files(self):
        self.fixture(["Reproduced"] * 3)
        self.trx.unlink()
        code, step = self.classify()
        self.assertEqual(code, 1)
        self.assertIn("UnexpectedFailure: **3**", step)
        self.assertFalse(self.output.exists())

    def test_cli_accepts_reproduced_defects_and_preserves_nunit_exit(self):
        self.fixture(["Reproduced"] * 3)
        code, step = self.classify()
        self.assertEqual(code, 0)
        self.assertIn("NUnit exit code: `1`", step)
        self.assertIn("Reproduced: **3**", step)
        root = ET.parse(self.output / "trx/Other/other-001.trx")
        self.assertTrue(all(r.get("outcome") == "Failed" for r in root.findall(".//t:UnitTestResult", NS)))

    def test_invalid_bug_json_reports_only_safe_code_and_bug(self):
        self.fixture(["Reproduced"] * 3)
        (self.run / "BUG-002/result.json").write_text("{PRIVATE_MARKER")
        code, step = self.classify()
        self.assertEqual(code, 1)
        self.assertIn("BUG-002 KD_JSON_INVALID", step)
        self.assertNotIn("PRIVATE_MARKER", step)
        self.assertFalse(self.output.exists())


class RegressionArtifactsTests(unittest.TestCase):
    def setUp(self):
        temp = TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.output = self.root / "out"
        for area in ("Api", "Web"):
            path = self.root / f"{area.lower()}.trx"
            cases = [(cls, method, "NotReproduced" if i else "Reproduced", "PRIVATE_MARKER")
                     for i, (cls, method) in enumerate(sorted(regression_identities(area)))]
            trx_fixture(cases).write(path, encoding="utf-8")

    def prepare(self):
        prepare_regression(self.root / "web.trx", self.root / "api.trx", self.output)

    def test_only_canonical_files_are_published_and_failure_is_preserved(self):
        (self.root / "aaa-web.trx").write_text("PRIVATE_MARKER")
        (self.root / "video.webm").write_text("PRIVATE_MARKER")
        self.prepare()
        files = ["Api/api-001.trx", "Web/web-001.trx"]
        self.assertEqual(sorted(p.relative_to(self.output).as_posix() for p in self.output.rglob("*.trx")), files)
        for name in files:
            content = (self.output / name).read_text()
            self.assertNotIn("PRIVATE_MARKER", content)
            rows = ET.fromstring(content).findall(".//t:UnitTestResult", NS)
            self.assertEqual(sum(row.get("outcome") == "Failed" for row in rows), 1)

    def test_reject_wrong_namespace_or_identity_without_partial_output(self):
        path = self.root / "api.trx"
        original = path.read_text()
        for payload, expected in (
            (original.replace(TRX_NAMESPACE, "https://example.invalid/PRIVATE_MARKER"), "TRX_NAMESPACE"),
            (original.replace('name="CreateBooking_ShouldReturnCreatedBookingData"', 'name="PRIVATE_MARKER"', 1),
             "TRX_DEFINITION_IDENTITY"),
            (original.replace('executed="4"', 'executed="3"'), "TRX_COUNTERS"),
            (original.replace('<ResultSummary outcome="Failed"', '<ResultSummary outcome="Aborted"'), "TRX_RUN_OUTCOME"),
            (original.replace('<TestEntries>', '<Untrusted><TestEntries>').replace('</TestEntries>', '</TestEntries></Untrusted>'),
             "TRX_NONCANONICAL_NODE"),
        ):
            with self.subTest(expected=expected):
                path.write_text(payload)
                with self.assertRaisesRegex(ValueError, expected):
                    self.prepare()
                self.assertFalse(self.output.exists())

    def test_reject_nested_trx_nodes_outside_canonical_tree(self):
        path = self.root / "web.trx"
        tree = ET.parse(path)
        root = tree.getroot()
        extra = ET.SubElement(root, f"{{{TRX_NAMESPACE}}}Output")
        results = ET.SubElement(extra, f"{{{TRX_NAMESPACE}}}Results")
        leaked = copy.deepcopy(root.find("t:Results/t:UnitTestResult", NS))
        leaked.set("testName", "PRIVATE_MARKER")
        results.append(leaked)
        tree.write(path, encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "TRX_NONCANONICAL_NODE"):
            self.prepare()
        self.assertFalse(self.output.exists())

    def test_ci_wrapper_keeps_failure_and_sensitive_output_private(self):
        # Git for Windows also provides Bash for a local check.
        bash = shutil.which("bash")
        if os.name == "nt":
            git = shutil.which("git")
            bash = str(Path(git).resolve().parents[1] / "bin/bash.exe") if git else None
        if not bash or not Path(bash).is_file():
            self.skipTest("Bash unavailable")
        root = Path(__file__).resolve().parents[2]
        completed = subprocess.run(
            [bash, "tools/run_private_ci.sh", "web", "--", "bash", "-c",
             "echo PRIVATE_MARKER; echo PRIVATE_MARKER >&2; exit 7"],
            cwd=root, env={**os.environ, "RUNNER_TEMP": str(self.root)},
            capture_output=True, text=True, check=False,
        )
        self.assertEqual(completed.returncode, 7, completed.stderr)
        self.assertEqual(completed.stdout.strip(), "web: exit 7")
        self.assertNotIn("PRIVATE_MARKER", completed.stdout + completed.stderr)
        self.assertEqual((self.root / "qa-private/web.exit").read_text().strip(), "7")
        self.assertEqual((self.root / "qa-private/web.log").read_text().count("PRIVATE_MARKER"), 2)


if __name__ == "__main__":
    unittest.main()
