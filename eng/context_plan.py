#!/usr/bin/env python3
"""План точного выборочного чтения. Не сканирует исходники или историю."""
from __future__ import annotations

import argparse
import json
from pathlib import Path, PurePosixPath
import sys

ROOT = Path(__file__).resolve().parents[1]
REGISTRY = ROOT / "eng/context-routes.json"


def doc_path(rel: str) -> Path:
    """Разрешить только безопасные Markdown-пути из реестра."""
    if not isinstance(rel, str):
        raise ValueError("Путь документа должен быть строкой")
    pure = PurePosixPath(rel)
    if pure.is_absolute() or ".." in pure.parts or "\\" in rel or pure.suffix != ".md":
        raise ValueError(f"Недопустимый путь документа: {rel!r}")
    if rel != "AGENTS.md" and not rel.startswith("docs/"):
        raise ValueError(f"Вне области owner-документов: {rel!r}")
    if rel.startswith("docs/archive/"):
        raise ValueError(f"Архив не входит в автоматический маршрут: {rel!r}")
    actual = (ROOT / rel).resolve(strict=True)
    if not actual.is_relative_to(ROOT) or not actual.is_file():
        raise ValueError(f"Вне репозитория или не файл: {rel!r}")
    return actual


def load_registry() -> dict:
    data = json.loads(REGISTRY.read_text(encoding="utf-8"))
    if data.get("schema_version") != 1:
        raise ValueError("Неподдерживаемая схема context-routes")
    baseline = data["baseline"]
    expected = ["AGENTS.md", "docs/PROJECT_STATE.md", "docs/INDEX.md"]
    if baseline != expected:
        raise ValueError("Изменён обязательный baseline")
    ids = [r["id"] for r in data["routes"]]
    if not ids or len(ids) != len(set(ids)):
        raise ValueError("Неверные или дублирующиеся route id")
    return data


def make_plan(registry: dict, route_id: str) -> dict:
    route = next((r for r in registry["routes"] if r["id"] == route_id), None)
    if route is None:
        raise ValueError(f"Неизвестный маршрут {route_id!r}; используйте --list")
    paths = registry["baseline"] + route["docs"]
    if len(paths) != len(set(paths)):
        raise ValueError(f"Повтор пути в {route_id}")
    docs = []
    for rel in paths:
        path = doc_path(rel)
        docs.append({"path": rel, "chars": len(path.read_text(encoding="utf-8"))})
    chars = sum(d["chars"] for d in docs)
    budget = route["budget_chars"]
    if not isinstance(budget, int) or budget <= 0:
        raise ValueError(f"Некорректный бюджет {route_id}")
    return {"route": route_id, "summary": route["summary"], "documents": docs,
            "total_chars": chars, "budget_chars": budget,
            "over_budget": chars > budget,
            "source_hints_planned_or_current": route.get("source_hints_planned_or_current", [])}


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--list", action="store_true", help="Показать краткий список маршрутов")
    mode.add_argument("--route", help="Выбрать точный route ID")
    parser.add_argument("--json", action="store_true", help="Машиночитаемый вывод")
    args = parser.parse_args()
    try:
        data = load_registry()
        if args.list:
            values = [{"id": r["id"], "summary": r["summary"]} for r in data["routes"]]
            if args.json:
                print(json.dumps(values, ensure_ascii=False, indent=2))
            else:
                for row in values:
                    print(f"{row['id']:<14} {row['summary']}")
            return 0
        plan = make_plan(data, args.route)
        if args.json:
            print(json.dumps(plan, ensure_ascii=False, indent=2))
        else:
            print(f"{plan['route']}: {plan['summary']}")
            for i, d in enumerate(plan["documents"], start=1):
                print(f"{i:2}. {d['path']:<38} {d['chars']:>5} chars")
            print(f"Итого: {plan['total_chars']}/{plan['budget_chars']} символов.")
            print("Подсказки путей исходников (могут ещё не существовать):")
            for rel in plan["source_hints_planned_or_current"]:
                print(f"  {rel}")
            if plan["over_budget"]:
                print("WARN: бюджет превышен. Читай по релевантным секциям, не теряя обязательный контракт.")
        return 0
    except (OSError, ValueError, KeyError, TypeError) as exc:
        print(f"ERROR: {exc}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
