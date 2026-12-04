"""Summarize SGH source coverage from Unity OpenCover XML files.

Only combine runs from the same game source revision. Coverage locations
refer to the line numbers and IL offsets of the compiled source.
"""

import argparse
import csv
from collections import defaultdict
from pathlib import Path
import sys
import xml.etree.ElementTree as ET


def line_ranges(numbers):
    ranges = []
    start = end = None
    for number in sorted(numbers):
        if end is not None and number != end + 1:
            ranges.append(str(start) if start == end else f"{start}-{end}")
            start = None
        if start is None:
            start = number
        end = number
    if start is not None:
        ranges.append(str(start) if start == end else f"{start}-{end}")
    return " ".join(ranges)


def summarize(inputs, source_root):
    sources = {
        path.relative_to(source_root).as_posix().lower(): path.relative_to(source_root).as_posix()
        for path in source_root.rglob("*.cs")
        if path.relative_to(source_root).parts[0] != "Tests"
    }
    lines = defaultdict(dict)
    branches = defaultdict(dict)
    for report in inputs:
        for module in ET.parse(report).getroot().findall("./Modules/Module"):
            paths = {}
            for entry in module.findall("./Files/File"):
                full_path = entry.attrib["fullPath"].replace("\\", "/").lower()
                _, separator, relative = full_path.rpartition("/assets/scripts/")
                if separator and relative in sources:
                    paths[entry.attrib["uid"]] = relative

            for point in module.iter("SequencePoint"):
                relative = paths.get(point.get("fileid"))
                if relative is not None:
                    line = int(point.attrib["sl"])
                    lines[relative][line] = lines[relative].get(line, False) or int(point.attrib["vc"]) > 0

            for method in module.findall("./Classes/Class/Methods/Method"):
                method_name = method.findtext("Name")
                file_ref = method.find("FileRef")
                for point in method.findall("./BranchPoints/BranchPoint"):
                    file_id = point.get("fileid")
                    if not file_id and file_ref is not None:
                        file_id = file_ref.get("uid")
                    relative = paths.get(file_id)
                    if relative is not None:
                        key = (method_name, point.get("offset"), point.get("path"))
                        branches[relative][key] = branches[relative].get(key, False) or int(point.attrib["vc"]) > 0

    rows = []
    for key, path in sources.items():
        line_hits = lines.get(key, {})
        branch_hits = branches.get(key, {})
        uncovered = line_ranges(line for line, visited in line_hits.items() if not visited)
        rows.append((f"Assets/Scripts/{path}", sum(line_hits.values()), len(line_hits),
                     sum(branch_hits.values()), len(branch_hits), uncovered))
    return sorted(rows, key=lambda row: (row[1] - row[2], row[0]))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("reports", nargs="+", type=Path, help="OpenCover XML files or directories containing them")
    parser.add_argument("--csv", type=Path, help="Write per-file line and branch counts")
    args = parser.parse_args()
    inputs = set()
    for path in args.reports:
        if path.is_dir():
            inputs.update(p.resolve() for p in path.rglob("*.xml"))
        elif path.is_file():
            inputs.add(path.resolve())
        else:
            parser.error(f"Coverage input does not exist: {path}")
    if not inputs:
        parser.error("No coverage XML files found")

    root = Path(__file__).resolve().parent.parent
    rows = summarize(sorted(inputs), root / "Assets" / "Scripts")
    _, covered, measured, covered_branches, measured_branches, _ = map(list, zip(*rows))
    if not sum(measured):
        parser.error("No line coverage for Assets/Scripts was found")
    print(f"Lines: {sum(covered)}/{sum(measured)} ({sum(covered) / sum(measured):.2%})")
    if sum(measured_branches):
        print(f"Branches: {sum(covered_branches)}/{sum(measured_branches)} "
              f"({sum(covered_branches) / sum(measured_branches):.2%})")
    else:
        print("Branches: no branch points recorded")
    for path, _, total, _, _, _ in rows:
        if total == 0:
            print(f"No measured lines: {path}", file=sys.stderr)

    if args.csv:
        with args.csv.open("w", encoding="utf-8", newline="") as stream:
            writer = csv.writer(stream)
            writer.writerow(("File", "Covered lines", "Measured lines", "Covered branches", "Measured branches",
                             "Uncovered line ranges"))
            writer.writerows(rows)


if __name__ == "__main__":
    main()
