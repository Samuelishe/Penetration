#!/usr/bin/env python3
"""Контроль навигации R0: UTF-8, ссылки, owner metadata, реестры и бюджеты."""
from __future__ import annotations

import json
import re
import sys
from pathlib import Path
from urllib.parse import unquote

from context_plan import ROOT, load_registry, make_plan

META = ("**Роль:**", "**Читать когда:**", "**Авторитет:**", "**Не является источником:**")
REQUIRED_ROOT = ("README.md", "AGENTS.md", "CODEX_START.md", ".gitignore", ".editorconfig")
EXPECTED_OWNER = {
    "PROJECT_VISION", "ARCHITECTURE", "VEHICLE_PHYSICS", "TANK_DATA", "COMBAT",
    "VISIBILITY", "AI", "BATTLE", "PROGRESSION", "ASSET_PIPELINE", "RENDERING",
    "ENVIRONMENT", "UX_CONTRACT", "UI_DESIGN", "CODING_GUIDELINES", "DEVELOPMENT",
    "DOCUMENTATION_GOVERNANCE", "TEST_EXECUTION", "VERSIONING", "THIRD_PARTY", "FILE_INDEX"
}
LINK = re.compile(r"\[[^\]\n]+\]\(([^)\n]+)\)")


def main() -> int:
    errors = []
    warnings = []
    for rel in REQUIRED_ROOT:
        if not (ROOT / rel).is_file():
            errors.append(f"missing root: {rel}")
    all_docs = sorted(ROOT.glob("*.md")) + sorted((ROOT / "docs").rglob("*.md"))
    for path in all_docs:
        rel = path.relative_to(ROOT)
        try:
            text = path.read_text(encoding="utf-8")
        except (OSError, UnicodeError) as exc:
            errors.append(f"{rel}: {exc}")
            continue
        if not text.strip().startswith("# ") or not text.endswith("\n"):
            errors.append(f"{rel}: нет заголовка первого уровня или конца строки")
        if path.parent == ROOT / "docs":
            for tag in META:
                if tag not in text:
                    errors.append(f"{rel}: нет {tag}")
        for raw in LINK.findall(text):
            dest = raw.split("#", 1)[0].strip()
            if not dest or "://" in dest or dest.startswith(("mailto:", "#")):
                continue
            target = (path.parent / unquote(dest)).resolve()
            if not target.is_relative_to(ROOT) or not target.exists():
                errors.append(f"{rel}: неверная локальная ссылка {raw!r}")
    try:
        reg = load_registry()
        idx = (ROOT / "docs/INDEX.md").read_text(encoding="utf-8")
        table_routes = {}
        for line in idx.splitlines():
            if not line.startswith("|"):
                continue
            cells = [c.strip() for c in line.strip("|").split("|")]
            if len(cells) == 3 and re.fullmatch(r"[a-z][a-z-]*", cells[0]):
                table_routes[cells[0]] = [f"docs/{n.strip()}.md" for n in cells[2].split(",")]
        registry_ids = {r["id"] for r in reg["routes"]}
        if set(table_routes) != registry_ids:
            errors.append("INDEX route IDs не совпадают с context-routes")
        owners = set()
        for route in reg["routes"]:
            rid = route["id"]
            if route["docs"] != table_routes.get(rid):
                errors.append(f"{rid}: порядок/owner paths отличаются от INDEX")
            owners.update(Path(p).stem for p in route["docs"])
            plan = make_plan(reg, rid)
            print(f"{rid:<14} {plan['total_chars']:>5}/{plan['budget_chars']} chars")
            if plan["over_budget"]:
                warnings.append(f"{rid}: превышен мягкий бюджет; разделить чтение по нужным секциям")
        missing = EXPECTED_OWNER - owners
        if missing:
            errors.append(f"не маршрутизируемые owner docs: {sorted(missing)}")
        tests = json.loads((ROOT / "eng/test-routes.json").read_text(encoding="utf-8"))
        if tests.get("schema_version") != 1:
            errors.append("неверная версия test-routes")
        ids = set()
        for t in tests["routes"]:
            if t["id"] in ids:
                errors.append(f"повтор test route: {t['id']}")
            ids.add(t["id"])
            if t["context_route"] not in registry_ids or t["tier"] not in ("F", "A", "M"):
                errors.append(f"неверный test route {t['id']}")
            if not t.get("expected_evidence"):
                errors.append(f"нет evidence для {t['id']}")
            if t["status"] == "READY":
                if not isinstance(t["command"], list) or not t["command"]:
                    errors.append(f"READY без вызова: {t['id']}")
            elif t["status"] == "PLANNED":
                if t["command"] is not None:
                    errors.append(f"PLANNED не должен притворяться исполняемым: {t['id']}")
            else:
                errors.append(f"неизвестный статус {t['status']}")
        if "docs" not in ids:
            errors.append("маршрут проверки документов отсутствует")
    except (OSError, KeyError, ValueError, TypeError) as exc:
        errors.append(str(exc))
    for item in warnings:
        print(f"WARN: {item}")
    for item in errors:
        print(f"ERROR: {item}", file=sys.stderr)
    print(f"Markdown: {len(all_docs)}, errors: {len(errors)}, warnings: {len(warnings)}")
    return int(bool(errors))


if __name__ == "__main__":
    raise SystemExit(main())
