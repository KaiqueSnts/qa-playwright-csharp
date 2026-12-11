#!/usr/bin/env python3
"""Create a minimal, privacy-safe TRX copy for public CI artifacts."""

from __future__ import annotations

import argparse
import os
import re
import shutil
import tempfile
import xml.etree.ElementTree as ET
from datetime import datetime
from pathlib import Path
from uuid import UUID


ALLOWED_RESULT_ATTRIBUTES = (
    "testName",
    "testId",
    "outcome",
    "duration",
    "startTime",
    "endTime",
    "executionId",
)
TRX_DURATION = re.compile(r"^(\d{1,6}):(\d{2}):(\d{2})(?:\.(\d{1,7}))?$")


def local_name(tag: str) -> str:
    return tag.rsplit("}", 1)[-1]


def namespace_of(tag: str) -> str:
    return tag[1:].split("}", 1)[0] if tag.startswith("{") else ""


def qname(name: str, namespace: str) -> str:
    return f"{{{namespace}}}{name}" if namespace else name


def descendants(element: ET.Element, name: str) -> list[ET.Element]:
    return [node for node in element.iter() if local_name(node.tag) == name]


def safe_parse(path: Path) -> ET.Element:
    raw = path.read_bytes()
    try:
        text = raw.decode("utf-8-sig")
    except UnicodeDecodeError as exc:
        raise ValueError("TRX must be UTF-8") from exc
    if re.search(r"<!\s*(?:DOCTYPE|ENTITY)\b", text, flags=re.IGNORECASE):
        raise ValueError("DTD and entity declarations are not allowed")
    root = ET.fromstring(text)
    if local_name(root.tag) != "TestRun":
        raise ValueError("expected a TRX TestRun root")
    return root


def safe_guid(value: str | None) -> str | None:
    if value is None:
        return None
    try:
        return str(UUID(value.strip("{}")))
    except (ValueError, AttributeError) as exc:
        raise ValueError("invalid TRX identifier") from exc


def safe_timestamp(value: str | None) -> str | None:
    if value is None:
        return None
    try:
        datetime.fromisoformat(value.replace("Z", "+00:00"))
    except ValueError as exc:
        raise ValueError("invalid TRX timestamp") from exc
    return value


def safe_duration(value: str | None) -> str | None:
    if value is None:
        return None
    match = TRX_DURATION.fullmatch(value)
    if not match or int(match.group(2)) > 59 or int(match.group(3)) > 59:
        raise ValueError("invalid TRX duration")
    return value


def safe_outcome(value: str | None) -> str | None:
    if value is None:
        return None
    return {
        "passed": "Passed",
        "failed": "Failed",
        "error": "Error",
        "timeout": "Timeout",
        "notexecuted": "NotExecuted",
        "not executed": "NotExecuted",
        "skipped": "NotExecuted",
    }.get(value.strip().lower(), "Unknown")


def sanitized_tree(root: ET.Element) -> ET.ElementTree:
    namespace = namespace_of(root.tag)
    safe_root = ET.Element(qname("TestRun", namespace))

    source_times = next(iter(descendants(root, "Times")), None)
    if source_times is not None:
        times = ET.SubElement(safe_root, qname("Times", namespace))
        for key in ("start", "finish"):
            value = safe_timestamp(source_times.get(key))
            if value is not None:
                times.set(key, value)

    source_results = descendants(root, "UnitTestResult")
    normalized_results: list[tuple[ET.Element, str | None, str | None]] = []
    referenced_ids: set[str] = set()
    execution_ids: set[str] = set()
    for source_result in source_results:
        test_id = safe_guid(source_result.get("testId"))
        execution_id = safe_guid(source_result.get("executionId"))
        if test_id is not None:
            referenced_ids.add(test_id)
        if execution_id is not None:
            execution_ids.add(execution_id)
        normalized_results.append((source_result, test_id, execution_id))

    definitions_parent = ET.SubElement(safe_root, qname("TestDefinitions", namespace))
    kept_definition_ids: set[str] = set()
    for source_definition in descendants(root, "UnitTest"):
        test_id = safe_guid(source_definition.get("id"))
        if not test_id or test_id not in referenced_ids:
            continue
        definition = ET.SubElement(definitions_parent, qname("UnitTest", namespace))
        definition.set("id", test_id)
        if source_definition.get("name") is not None:
            definition.set("name", source_definition.get("name", ""))
        kept_definition_ids.add(test_id)

        method_source = next(iter(descendants(source_definition, "TestMethod")), None)
        if method_source is not None:
            method = ET.SubElement(definition, qname("TestMethod", namespace))
            for key in ("className", "name"):
                value = method_source.get(key)
                if value is not None:
                    method.set(key, value)

        category_sources = descendants(source_definition, "TestCategory")
        items = [item for category in category_sources for item in descendants(category, "TestCategoryItem")]
        if items:
            categories = ET.SubElement(definition, qname("TestCategory", namespace))
            for source_item in items:
                item = ET.SubElement(categories, qname("TestCategoryItem", namespace))
                for key in ("TestCategory", "name"):
                    value = source_item.get(key)
                    if value is not None and value.lower() in {"api", "web"}:
                        item.set(key, value)

    entries_parent = ET.SubElement(safe_root, qname("TestEntries", namespace))
    for entry in descendants(root, "TestEntry"):
        test_id = safe_guid(entry.get("testId"))
        execution_id = safe_guid(entry.get("executionId"))
        if test_id in kept_definition_ids and execution_id in execution_ids:
            safe_entry = ET.SubElement(entries_parent, qname("TestEntry", namespace))
            safe_entry.set("testId", test_id or "")
            safe_entry.set("executionId", execution_id or "")

    results_parent = ET.SubElement(safe_root, qname("Results", namespace))
    for source_result, normalized_test_id, normalized_execution_id in normalized_results:
        result = ET.SubElement(results_parent, qname("UnitTestResult", namespace))
        for key in ALLOWED_RESULT_ATTRIBUTES:
            value = source_result.get(key)
            if value is not None:
                if key == "testId":
                    value = normalized_test_id
                elif key == "executionId":
                    value = normalized_execution_id
                elif key == "outcome":
                    value = safe_outcome(value)
                elif key == "duration":
                    value = safe_duration(value)
                elif key in {"startTime", "endTime"}:
                    value = safe_timestamp(value)
                if value is not None:
                    result.set(key, value)

    return ET.ElementTree(safe_root)


def sanitize(input_root: Path, output_root: Path) -> int:
    input_root = input_root.resolve()
    output_root = output_root.resolve()
    if not input_root.is_dir():
        raise ValueError("input directory does not exist")
    if input_root == output_root or input_root in output_root.parents or output_root in input_root.parents:
        raise ValueError("input and output directories must not overlap")
    sources = sorted(path for path in input_root.rglob("*.trx") if path.is_file() and not path.is_symlink())
    if not sources:
        raise ValueError("no TRX files found")
    if output_root.exists():
        raise ValueError("output directory already exists; refusing to overwrite it")

    sanitized: list[tuple[Path, ET.ElementTree]] = []
    origin_counts = {"api": 0, "web": 0, "other": 0}
    for source in sources:
        relative_source = source.relative_to(input_root)
        path_parts = {part.lower() for part in relative_source.parts[:-1]}
        basename = source.name.lower()
        origin = "api" if "api" in path_parts or basename.startswith("api") else (
            "web" if "web" in path_parts or basename.startswith("web") else "other"
        )
        origin_counts[origin] += 1
        safe_name = f"{origin}-{origin_counts[origin]:03d}.trx"
        relative = Path(origin.title()) / safe_name
        sanitized.append((relative, sanitized_tree(safe_parse(source))))

    output_root.parent.mkdir(parents=True, exist_ok=True)
    stage = Path(tempfile.mkdtemp(prefix=".trx-safe-", dir=output_root.parent))
    try:
        for relative, tree in sanitized:
            destination = stage / relative
            destination.parent.mkdir(parents=True, exist_ok=True)
            namespace = namespace_of(tree.getroot().tag)
            if namespace:
                ET.register_namespace("", namespace)
            tree.write(destination, encoding="utf-8", xml_declaration=True)
        os.rename(stage, output_root)
    except Exception:
        # Remove only the staging directory created by this invocation.
        shutil.rmtree(stage, ignore_errors=True)
        raise
    return len(sanitized)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--input-root", type=Path, required=True)
    parser.add_argument("--output-root", type=Path, required=True)
    args = parser.parse_args()
    try:
        count = sanitize(args.input_root, args.output_root)
    except (OSError, ValueError, ET.ParseError) as exc:
        print(f"TRX sanitization failed: {type(exc).__name__}")
        return 1
    print(f"Sanitized {count} TRX file(s)")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
