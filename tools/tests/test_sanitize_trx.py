import tempfile
import unittest
import xml.etree.ElementTree as ET
from pathlib import Path

from tools.sanitize_trx import sanitize


NS = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"


def fixture() -> str:
    return f'''<?xml version="1.0" encoding="utf-8"?>
<TestRun xmlns="{NS}" runUser="SENSITIVE_RUN_USER">
  <Times start="2026-11-25T10:00:00Z" finish="2026-11-25T10:00:05Z" />
  <TestDefinitions>
    <UnitTest id="11111111-1111-4111-8111-111111111111" name="Pass" storage="SENSITIVE_PATH"><TestMethod className="Project.Tests.Api.BookingTests" name="pass" /><TestCategory><TestCategoryItem TestCategory="Api" /></TestCategory><TestResult><Output><StdOut>SENSITIVE_DEFINITION_LOG</StdOut></Output></TestResult></UnitTest>
    <UnitTest id="22222222-2222-4222-8222-222222222222" name="Fail"><TestMethod className="Project.Tests.Web.LoginTests" name="fail" /><TestCategory><TestCategoryItem TestCategory="Web" /></TestCategory></UnitTest>
    <UnitTest id="33333333-3333-4333-8333-333333333333" name="Error"><TestMethod className="Project.Tests.Api.BookingTests" name="error" /></UnitTest>
    <UnitTest id="44444444-4444-4444-8444-444444444444" name="Skip"><TestMethod className="Project.Tests.Web.LoginTests" name="skip" /></UnitTest>
  </TestDefinitions>
  <TestEntries>
    <TestEntry testId="11111111-1111-4111-8111-111111111111" executionId="aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa" />
    <TestEntry testId="22222222-2222-4222-8222-222222222222" executionId="bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb" />
    <TestEntry testId="33333333-3333-4333-8333-333333333333" executionId="cccccccc-cccc-4ccc-8ccc-cccccccccccc" />
    <TestEntry testId="44444444-4444-4444-8444-444444444444" executionId="dddddddd-dddd-4ddd-8ddd-dddddddddddd" />
  </TestEntries>
  <Results>
    <UnitTestResult testName="Api.Pass" testId="11111111-1111-4111-8111-111111111111" executionId="aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa" outcome="Passed" duration="00:00:01.0000000" startTime="2026-11-25T10:00:00Z" endTime="2026-11-25T10:00:01Z">
      <Output><StdOut>SENSITIVE_STDOUT</StdOut><ErrorInfo><Message>SENSITIVE_FAILURE</Message><StackTrace>SENSITIVE_STACK</StackTrace></ErrorInfo></Output>
      <ResultFiles><ResultFile path="SENSITIVE_ATTACHMENT" /></ResultFiles>
    </UnitTestResult>
    <UnitTestResult testName="Web.Fail" testId="22222222-2222-4222-8222-222222222222" executionId="bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb" outcome="Failed" duration="00:00:02.0000000"><Output><ErrorInfo><Message>SENSITIVE_FAIL_MESSAGE</Message></ErrorInfo></Output></UnitTestResult>
    <UnitTestResult testName="Api.Error" testId="33333333-3333-4333-8333-333333333333" executionId="cccccccc-cccc-4ccc-8ccc-cccccccccccc" outcome="Error" duration="00:00:03.0000000"><Output><ErrorInfo><StackTrace>SENSITIVE_ERROR_STACK</StackTrace></ErrorInfo></Output></UnitTestResult>
    <UnitTestResult testName="Web.Skip" testId="44444444-4444-4444-8444-444444444444" executionId="dddddddd-dddd-4ddd-8ddd-dddddddddddd" outcome="NotExecuted" duration="00:00:00.0000000"><Output><StdOut>SENSITIVE_SKIP_LOG</StdOut></Output></UnitTestResult>
  </Results>
  <ResultSummary outcome="Failed"><Counters total="4" failed="1" /></ResultSummary>
</TestRun>'''


class TrxSanitizerTests(unittest.TestCase):
    def test_whitelists_structure_and_retains_hub_fields(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            input_root = root / "input"
            output_root = root / "output"
            (input_root / "SensitiveName" / "KAIQUE").mkdir(parents=True)
            (input_root / "SensitiveName" / "KAIQUE" / "api.trx").write_text(fixture(), encoding="utf-8")

            self.assertEqual(1, sanitize(input_root, output_root))
            output = output_root / "Api" / "api-001.trx"
            parsed = ET.parse(output).getroot()
            text = output.read_text(encoding="utf-8")
            self.assertEqual(f"{{{NS}}}TestRun", parsed.tag)
            self.assertIn(f'<TestRun xmlns="{NS}">', text)
            self.assertNotIn("ns0:", text)
            for marker in ("SENSITIVE_", "SensitiveName", "KAIQUE", "ResultSummary", "ResultFiles", "Output"):
                self.assertNotIn(marker, text)
            results = [n for n in parsed.iter() if n.tag.endswith("UnitTestResult")]
            definitions = [n for n in parsed.iter() if n.tag.endswith("UnitTest")]
            methods = [n for n in parsed.iter() if n.tag.endswith("TestMethod")]
            category_items = [n for n in parsed.iter() if n.tag.endswith("TestCategoryItem")]
            by_id = {result.get("testId"): result for result in results}
            self.assertEqual(4, len(by_id))
            pass_id = "11111111-1111-4111-8111-111111111111"
            fail_id = "22222222-2222-4222-8222-222222222222"
            error_id = "33333333-3333-4333-8333-333333333333"
            skip_id = "44444444-4444-4444-8444-444444444444"
            self.assertEqual("Api.Pass", by_id[pass_id].get("testName"))
            self.assertEqual("Passed", by_id[pass_id].get("outcome"))
            self.assertEqual("00:00:01.0000000", by_id[pass_id].get("duration"))
            self.assertEqual("Failed", by_id[fail_id].get("outcome"))
            self.assertEqual("Error", by_id[error_id].get("outcome"))
            self.assertEqual("NotExecuted", by_id[skip_id].get("outcome"))
            self.assertEqual(pass_id, definitions[0].get("id"))
            self.assertEqual("Project.Tests.Api.BookingTests", methods[0].get("className"))
            self.assertEqual("Api", category_items[0].get("TestCategory"))
            self.assertTrue(output.name.startswith("api"))

    def test_malformed_input_fails_without_creating_output(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            input_root = root / "input"
            input_root.mkdir()
            (input_root / "api.trx").write_text("<TestRun>", encoding="utf-8")
            output_root = root / "safe-output"
            with self.assertRaises(ET.ParseError):
                sanitize(input_root, output_root)
            self.assertFalse(output_root.exists())

    def test_dtd_is_rejected_without_output(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            input_root = root / "input"
            input_root.mkdir()
            (input_root / "api.trx").write_text('<!DOCTYPE TestRun [<!ENTITY x "secret">]><TestRun/>', encoding="utf-8")
            output_root = root / "safe-output"
            with self.assertRaisesRegex(ValueError, "DTD"):
                sanitize(input_root, output_root)
            self.assertFalse(output_root.exists())

    def test_overlapping_paths_are_rejected(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            input_root = root / "input"
            input_root.mkdir()
            with self.assertRaisesRegex(ValueError, "overlap"):
                sanitize(input_root, input_root / "safe-output")
            self.assertFalse((input_root / "safe-output").exists())

    def test_existing_output_is_not_overwritten(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            input_root = root / "input"
            input_root.mkdir()
            (input_root / "api.trx").write_text(fixture(), encoding="utf-8")
            output_root = root / "output"
            output_root.mkdir()
            sentinel = output_root / "keep.txt"
            sentinel.write_text("KEEP", encoding="utf-8")
            with self.assertRaisesRegex(ValueError, "refusing to overwrite"):
                sanitize(input_root, output_root)
            self.assertEqual("KEEP", sentinel.read_text(encoding="utf-8"))

    def test_unrecognized_outcome_is_normalized(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            input_root = root / "input"
            input_root.mkdir()
            payload = fixture().replace('outcome="Passed"', 'outcome="SENSITIVE_ENUM_VALUE"')
            (input_root / "api.trx").write_text(payload, encoding="utf-8")
            output_root = root / "output"
            sanitize(input_root, output_root)
            safe_file = output_root / "Api" / "api-001.trx"
            result = next(n for n in ET.parse(safe_file).getroot().iter() if n.tag.endswith("UnitTestResult"))
            self.assertEqual("Unknown", result.get("outcome"))
            self.assertNotIn("SENSITIVE_ENUM_VALUE", safe_file.read_text(encoding="utf-8"))

    def test_invalid_duration_timestamp_and_ids_fail_closed(self):
        mutations = (
            ('duration="00:00:01.0000000"', 'duration="SENSITIVE_DURATION"'),
            ('startTime="2026-11-25T10:00:00Z"', 'startTime="SENSITIVE_TIMESTAMP"'),
            ('testId="11111111-1111-4111-8111-111111111111"', 'testId="SENSITIVE_ID"'),
        )
        for old, new in mutations:
            with self.subTest(field=new), tempfile.TemporaryDirectory() as tmp:
                root = Path(tmp)
                input_root = root / "input"
                input_root.mkdir()
                (input_root / "api.trx").write_text(fixture().replace(old, new, 1), encoding="utf-8")
                output_root = root / "output"
                with self.assertRaises(ValueError):
                    sanitize(input_root, output_root)
                self.assertFalse(output_root.exists())


if __name__ == "__main__":
    unittest.main()
