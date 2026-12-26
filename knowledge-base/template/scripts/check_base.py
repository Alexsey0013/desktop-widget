"""Проверка базы знаний: битые ссылки, карточки вне оглавления, повторы имён, похожее на секреты.

Только читает файлы, в сеть не ходит. Запуск: python scripts/check_base.py [папка базы]
Код выхода: 0 – порядок, 1 – есть замечания, 2 – это не база.
"""
import re
import sys
from collections import defaultdict
from pathlib import Path

WIKI_LINK = re.compile(r"\[\[([^\]|#]+)")
CODE = re.compile(r"```.*?```|`[^`\n]*`", re.S)
SECRETS = {
    "ключ API": re.compile(r"\b(?:sk-[\w-]{20,}|AIza[\w-]{30,}|gh[pousr]_\w{30,}|github_pat_\w{30,}|AKIA[0-9A-Z]{16})"),
    "токен Telegram-бота": re.compile(r"\b\d{8,12}:[\w-]{35}\b"),
    "закрытый ключ": re.compile(r"-----BEGIN [A-Z ]*PRIVATE KEY-----"),
    "номер карты": re.compile(r"\b(?:\d{4}[ -]){3}\d{4}\b"),
}


def name(text):
    return text.strip().split("/")[-1].removesuffix(".md").casefold()


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    base = Path(sys.argv[1] if len(sys.argv) > 1 else Path(__file__).parent.parent).resolve()
    index = base / "02_Знания" / "INDEX.md"
    if not index.is_file():
        print(f"Не нашёл {index}")
        return 2

    inbox, notes = base / "03_Входящие", base / "04_Заметки"
    pages, raw = {}, {}
    for file in sorted(base.rglob("*")):
        parts = file.relative_to(base).parts
        if file.suffix not in (".md", ".txt") or any(p.startswith(".") for p in parts):
            continue
        text = file.read_text(encoding="utf-8-sig", errors="replace")
        own = inbox in file.parents or notes in file.parents or parts[0] == "skills"
        (raw if own else pages)[file] = text

    show = lambda file: file.relative_to(base).as_posix()
    links = {file: {name(x) for x in WIKI_LINK.findall(CODE.sub("", text))} for file, text in pages.items()}
    known = {name(f.name) for f in [*pages, *raw]}
    same = defaultdict(list)
    for file in pages:
        same[name(file.name)].append(show(file))

    found = [f"битая ссылка: {show(f)} → [[{x}]]" for f, all_ in links.items() for x in sorted(all_ - known)]
    found += [f"нет в оглавлении: {show(f)}" for f in pages
              if index.parent in f.parents and f != index and name(f.name) not in links[index]]
    found += [f"одинаковые имена: {', '.join(files)}" for files in same.values() if len(files) > 1]
    found += [f"похоже на {kind}: {show(f)}" for f, text in {**pages, **raw}.items()
              for kind, rule in SECRETS.items() if rule.search(text)]

    print("\n".join(found) or "Порядок, замечаний нет.")
    return 1 if found else 0


if __name__ == "__main__":
    sys.exit(main())
