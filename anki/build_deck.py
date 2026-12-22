"""Đóng gói anki/cards/<mục>.toml thành anki/Technical.apkg.

Cấu trúc deck:   Technical::<Mục>::1. Theory | 2. Q&A | 3. Quiz
Note type riêng (Technical Theory / Q&A / Quiz, xem templates.py) đi kèm trong .apkg.

Mỗi mục một file TOML gồm các bảng [[theory]], [[qa]], [[quiz]] (xem anki/README.md).
Nội dung viết bằng Markdown rút gọn: `code`, **đậm**, "- " gạch đầu dòng, "1. " đánh số,
dòng trống tách đoạn, ``` cho khối code hiếm hoi. Script tự escape HTML.

Lỗi cứng (sai TOML, thiếu trường, trùng câu hỏi...) dừng build.
Quy tắc chất lượng (quy mô, tỉ lệ core, phân bố đáp án, độ phủ topic) chỉ in WARN.

Chạy:  python anki/build_deck.py
Cần:   pip install --user genanki
"""

import html
import math
import re
import sys
import tomllib
import zlib
from collections import Counter
from dataclasses import dataclass
from pathlib import Path

import genanki

ROOT_DECK = "Technical"
HERE = Path(__file__).resolve().parent
CARDS_DIR = HERE / "cards"
OUTPUT = HERE / "Technical.apkg"

# Tên file trong cards/ (bỏ .toml) → tên deck. Thêm mục mới: tạo file + thêm một dòng ở đây.
SECTIONS = {
    "01-csharp-basics": "01. C# Basics",
    "02-linq-async": "02. LINQ & Async",
    "03-dotnet-cli": "03. .NET CLI & Multi-Project",
    "04-git-http": "04. Git & HTTP",
    "05-database": "05. Database Fundamentals",
    "06-efcore-basics": "06. EF Core Basics",
    "07-efcore-advanced": "07. EF Core Advanced",
    "08-aspnetcore-basics": "08. ASP.NET Core Basics",
    "09-orm-webapi": "09. ORM & Web API",
    "10-dependency-injection": "10. Dependency Injection",
    "11-caching": "11. Caching",
    "12-docker": "12. Docker",
    "13-clean-architecture": "13. Clean Architecture",
    "14-tickethub": "14. TicketHub",
    "15-databases": "15. Databases",
    "16-logging": "16. Logging",
    "17-api-clients": "17. API Clients",
    "18-realtime": "18. Real-Time",
    "19-object-mapping": "19. Object Mapping",
    "20-validation": "20. Validation",
    "21-task-scheduling": "21. Task Scheduling",
    "22-testing": "22. Testing",
    "23-microservices": "23. Microservices",
    "24-containerization": "24. Containerization",
    "25-auth-oauth": "25. Auth OAuth",
    "26-service-communication": "26. Service Communication",
    "27-data-consistency": "27. Data Consistency",
    "28-observability": "28. Observability",
    "29-orchestration": "29. Orchestration",
    "30-kafka": "30. Kafka",
}

# Quy mô mong muốn mỗi mục (mức mềm ±10%)
TARGETS = {
    "01-csharp-basics": (45, 55),
    "02-linq-async": (35, 45),
    "03-dotnet-cli": (25, 35),
    "04-git-http": (45, 55),
    "05-database": (45, 55),
    "06-efcore-basics": (25, 35),
    "07-efcore-advanced": (25, 35),
    "08-aspnetcore-basics": (35, 45),
    "09-orm-webapi": (25, 35),
    "10-dependency-injection": (30, 40),
    "11-caching": (35, 45),
    "12-docker": (15, 25),
    "13-clean-architecture": (22, 32),
    "14-tickethub": (20, 30),
    "15-databases": (12, 18),
    "16-logging": (24, 32),
    "17-api-clients": (24, 32),
    "18-realtime": (16, 24),
    "19-object-mapping": (16, 24),
    "20-validation": (16, 24),
    "21-task-scheduling": (18, 26),
    "22-testing": (22, 30),
    "23-microservices": (22, 30),
    "24-containerization": (22, 30),
    "25-auth-oauth": (22, 30),
    "26-service-communication": (30, 40),
    "27-data-consistency": (16, 24),
    "28-observability": (18, 26),
    "29-orchestration": (22, 30),
    "30-kafka": (18, 24),
}

# Mỗi gạch đầu dòng "Trọng tâm" trong spec = một topic, cần ít nhất một thẻ
EXPECTED_TOPICS = {
    "01-csharp-basics": [
        "dotnet-platform", "type-system", "equality", "generics", "nullability", "strings",
        "exceptions", "gc-dispose", "code-style", "oop", "delegates-lambda", "language-features",
    ],
    "02-linq-async": [
        "deferred-execution", "ienumerable-iqueryable", "first-single", "projection-grouping",
        "async-basics", "async-pitfalls", "whenall", "cancellation-configureawait", "async-enumerable",
    ],
    "03-dotnet-cli": [
        "cli-commands", "solution", "csproj", "dependencies", "build-props", "build-config", "publish", "dotnet-tool",
    ],
    "04-git-http": [
        "git-model", "merge-rebase", "undo", "remote-sync", "gitignore-attributes", "stash-cherrypick-conflict",
        "repo-hosting",
        "http-methods", "status-codes", "http-headers", "stateless-cookies-cors", "https-tls", "http-versions",
    ],
    "05-database": [
        "sql-basics", "design", "constraints", "indexes", "transactions", "stored-procedures", "triggers",
    ],
    "06-efcore-basics": [
        "orm-dbcontext", "packages-tools", "conventions", "fluent-api", "relationships", "migrations", "ensurecreated",
    ],
    "07-efcore-advanced": [
        "change-tracker", "no-tracking", "eager-loading", "explicit-lazy-loading", "n-plus-one", "split-query", "projection",
    ],
    "08-aspnetcore-basics": [
        "program-pipeline", "middleware-order", "configuration", "options-pattern", "controllers", "routing-binding",
        "action-results", "custom-middleware", "filters", "minimal-api",
    ],
    "09-orm-webapi": [
        "dbcontext-di", "crud-api", "update-strategies", "migrations-lifecycle", "dapper-basics", "ef-vs-dapper",
        "n-plus-one", "sql-injection", "benchmarking",
    ],
    "10-dependency-injection": [
        "lifetimes", "captive-dependency", "scope-in-singleton", "service-layer", "service-results", "di-registration",
        "repository-uow", "generic-repository", "save-changes-owner", "scrutor",
    ],
    "11-caching": [
        "cache-basics", "memory-cache", "expiration", "invalidation", "cache-mutation", "stampede", "size-limit",
        "multi-instance", "distributed-cache", "serialization", "memory-vs-distributed",
        "redis-basics", "redis-persistence", "redis-storage", "cache-placement", "cache-authorization",
        "cache-failure", "list-versioning", "invalidation-order", "cache-keys",
    ],
    "12-docker": [
        "why-docker", "image", "container-lifecycle", "env-config", "port-mapping", "volume", "network",
    ],
    "13-clean-architecture": [
        "dependency-rule", "dependency-inversion", "layers-in-dotnet", "rich-domain", "modular-monolith",
        "clean-vs-onion", "when-not-to-layer", "concurrency", "solid",
    ],
    "14-tickethub": [
        "requirements", "data-ownership", "multi-dbcontext", "rich-entity-mapping", "xmin-concurrency",
        "postgres-utc", "client-generated-keys", "jwt-validation", "claims-mapping", "authn-vs-authz",
        "custom-policy", "status-codes-idor", "domain-errors", "light-cqrs", "paging",
        "module-communication", "integration-events", "hold-concurrency", "payment-flow",
    ],
    "15-databases": [
        "nosql-families", "consistency", "schema-on-read", "jsonb-gin", "btree-like", "inverted-index",
        "postgres-fts", "unaccent-immutable", "elasticsearch", "es-source-of-truth", "choosing-db",
    ],
    "16-logging": [
        "structured-logging", "ilogger-vs-serilog", "message-template", "levels", "sinks-config", "bootstrap-logger",
        "request-logging", "enrichers", "correlation-id", "traceid", "middleware-order", "seq", "logger-message",
        "where-to-log", "exception-context", "mongodb-basics", "mongo-transactions",
    ],
    "17-api-clients": [
        "rest-design", "status-codes", "versioning", "idempotency", "pagination", "sorting-filtering", "openapi",
        "httpclientfactory", "resilience-strategies", "polly-pipeline", "safe-retry", "rest-graphql-grpc",
    ],
    "18-realtime": [
        "push-techniques", "signalr-negotiate", "hub-basics", "groups", "ihubcontext", "js-client", "reconnect",
        "hub-errors", "hub-auth", "backplane", "signalr-vs-broker",
    ],
    "19-object-mapping": [
        "why-dto-mapping", "manual-mapping", "automapper-conventions", "automapper-config", "assert-config",
        "automapper-license", "mapster", "mapperly", "projection-ef", "choose-mapper",
    ],
    "20-validation": [
        "validation-layers", "builtin-rules", "error-codes", "conditions-collections", "shared-rules-time",
        "async-rules", "minimal-api-filter", "problem-details", "testing-validators", "dataannotations-net10",
    ],
    "21-task-scheduling": [
        "hosted-service-basics", "lifecycle-net10", "scope-per-tick", "periodic-job-design", "multi-instance",
        "hangfire-architecture", "hangfire-job-types", "hangfire-serialization", "hangfire-reliability",
        "hangfire-dashboard", "choose-scheduler",
    ],
    "22-testing": [
        "test-types", "xunit-setup", "test-structure", "test-doubles", "nsubstitute", "state-vs-interaction",
        "fake-logger", "web-app-factory", "testcontainers", "test-services", "test-isolation", "coverage",
    ],
    "23-microservices": [
        "what-is-microservices", "monolith-comparison", "benefits-costs", "when-not", "bounded-context",
        "service-boundaries", "database-per-service", "architecture-test", "sync-vs-async", "broker-patterns",
        "rabbitmq-vs-kafka", "delivery-guarantees", "api-gateway",
    ],
    "24-containerization": [
        "dockerfile-basics", "dockerignore", "layer-cache", "multi-stage", "dotnet-images", "container-vs-local",
        "compose-network", "compose-volumes", "startup-health-restart", "migration-bundle", "compose-config",
        "secrets", "identity-in-container",
    ],
    "25-auth-oauth": [
        "oauth-vs-oidc", "client-types", "auth-code-pkce", "client-credentials", "discovery-jwks", "jwt-structure",
        "token-types", "claims", "refresh-rotation", "revocation", "jwtbearer-validation", "token-validation-params",
        "rejection-diagnostics", "scope-policy", "fallback-policy", "jwt-testing",
    ],
    "26-service-communication": [
        "service-vs-module", "sync-vs-async", "hangfire-http", "idempotent-receiver", "grpc-proto", "grpc-transport",
        "grpc-vs-rest", "rabbitmq-basics", "masstransit-publish-consume", "message-contract", "competing-vs-fanout",
        "at-least-once", "consumer-retry", "dead-letter", "idempotent-concurrency", "api-gateway", "yarp-routing",
        "gateway-auth", "gateway-rate-limit", "forwarded-headers", "retry-layers", "standard-resilience",
        "gateway-timeout-health", "compose-networking",
    ],
    "27-data-consistency": [
        "dual-write", "transactional-outbox", "outbox-guarantees", "masstransit-outbox-setup", "publish-before-save",
        "saga-basics", "compensation", "choreography", "orchestration-state-machine", "saga-comparison", "saga-persistence",
    ],
    "28-observability": [
        "three-pillars", "trace-span-traceid", "traceid-propagation", "masstransit-listener", "serilog-seq",
        "correlation-vs-traceid", "otel-components", "otlp-exporter", "otel-setup", "reading-trace", "sampler",
        "metrics-export", "liveness-readiness", "degraded-status", "health-json",
    ],
    "29-orchestration": [
        "aspire-components", "aspire-resources", "aspire-env-config", "aspire-resource-names", "aspire-service-discovery",
        "aspire-lifecycle", "aspire-vs-compose", "k8s-desired-state", "k8s-cluster-components", "k8s-manifest-labels",
        "pod-lifecycle", "deployment-replicaset", "k8s-service", "service-load-balancing", "configmap-secret", "k8s-probes",
        "rolling-update", "kind-image-loading", "statefulset-pvc", "k8s-job", "secret-from-file", "no-depends-on",
        "pod-host-networking", "stateless-scaling", "db-pod-restart", "hpa",
    ],
    "30-kafka": [
        "log-vs-queue", "topic-partition-offset", "key-partitioning", "partitioner-hash", "consumer-group", "rebalance",
        "offset-commit", "idempotent-consumer", "replay-reset", "lag", "kraft-listeners", "bridge-outbox",
        "producer-acks-idempotence", "auto-create-topic", "kafka-vs-rabbitmq", "confluent-consumer-loop",
    ],
}

CORE_RATIO = (0.60, 0.70)
PITFALL_RATIO = (0.20, 0.30)
MAX_LETTER_SHARE = 0.35

# Trường bắt buộc của từng loại thẻ; "pitfall" là trường tùy chọn chung
SCHEMA = {
    "theory": ["term", "explain", "level", "topics"],
    "qa": ["q", "a", "level", "topics"],
    "quiz": ["q", "options", "answer", "explain", "level", "topics"],
}
OPTIONAL = {"pitfall"}


@dataclass
class Card:
    section: str
    kind: str
    key: str
    fields: list[str]
    tags: list[str]
    correct: str | None
    where: str


def section_label(section: str) -> str:
    return SECTIONS[section].replace(". ", " · ", 1)


def card_guid(card: Card) -> str:
    # GUID chỉ phụ thuộc loại + nội dung chính: sửa giải thích / tag rồi import lại → giữ lịch ôn
    return genanki.guid_for(f"technical|{card.kind}|{card.key}")


# ---------------------------------------------------------------- Markdown rút gọn → HTML

BULLET = re.compile(r"^- (.*)$")
NUMBERED = re.compile(r"^\d+\. (.*)$")


def inline(text: str) -> str:
    # Phần trong `...` giữ nguyên chữ (chỉ escape); phần ngoài mới xử lý **đậm**
    if text.count("`") % 2:
        raise ValueError(f"số dấu ` lẻ (thiếu dấu đóng code): {text}")
    parts = text.split("`")
    out = []
    for i, part in enumerate(parts):
        if i % 2:
            out.append(f"<code>{html.escape(part, quote=False)}</code>")
        else:
            out.append(re.sub(r"\*\*(.+?)\*\*", r"<b>\1</b>", html.escape(part, quote=False)))
    return "".join(out)


TABLE_SEPARATOR = re.compile(r"^\|(\s*:?-+:?\s*\|)+$")


def table_cells(row: str) -> list[str]:
    # Tách theo | nhưng bỏ qua | nằm trong `code`
    cells, current, in_code = [], [], False
    for ch in row.strip().strip("|"):
        if ch == "`":
            in_code = not in_code
        if ch == "|" and not in_code:
            cells.append("".join(current).strip())
            current = []
        else:
            current.append(ch)
    cells.append("".join(current).strip())
    return cells


def table_html(rows: list[str]) -> str:
    header = None
    if len(rows) >= 2 and TABLE_SEPARATOR.match(rows[1]):
        header, rows = rows[0], rows[2:]
    out = ['<table>']
    if header is not None:
        out.append("<thead><tr>" + "".join(f"<th>{inline(c)}</th>" for c in table_cells(header)) + "</tr></thead>")
    out.append("<tbody>")
    for row in rows:
        out.append("<tr>" + "".join(f"<td>{inline(c)}</td>" for c in table_cells(row)) + "</tr>")
    out.append("</tbody></table>")
    return "".join(out)


def md_to_html(text: str) -> str:
    blocks = []  # (loại, danh sách dòng)
    fence = None
    for line in text.strip().splitlines():
        line = line.rstrip()
        if fence is not None:
            if line.strip().startswith("```"):
                blocks.append(("pre", fence))
                fence = None
            else:
                fence.append(line)
            continue
        if line.strip().startswith("```"):
            fence = []
            continue
        stripped = line.strip()
        if not stripped:
            blocks.append(("gap", []))
            continue
        if stripped.startswith("|"):
            if blocks and blocks[-1][0] == "table":
                blocks[-1][1].append(stripped)
            else:
                blocks.append(("table", [stripped]))
            continue
        for kind, pattern in (("ul", BULLET), ("ol", NUMBERED)):
            match = pattern.match(stripped)
            if match:
                break
        else:
            kind, match = "p", None
        content = match.group(1) if match else stripped
        if blocks and blocks[-1][0] == kind:
            blocks[-1][1].append(content)
        else:
            blocks.append((kind, [content]))
    if fence is not None:
        blocks.append(("pre", fence))

    blocks = [b for b in blocks if b[0] != "gap"]
    if len(blocks) == 1 and blocks[0][0] == "p":
        return "<br>".join(inline(line) for line in blocks[0][1])

    out = []
    for kind, lines in blocks:
        if kind == "p":
            out.append("<p>" + "<br>".join(inline(line) for line in lines) + "</p>")
        elif kind == "pre":
            out.append("<pre>" + html.escape("\n".join(lines), quote=False) + "</pre>")
        elif kind == "table":
            out.append(table_html(lines))
        else:
            out.append(f"<{kind}>" + "".join(f"<li>{inline(line)}</li>" for line in lines) + f"</{kind}>")
    return "".join(out)


def options_html(options: list[str], where: str) -> tuple[str, str]:
    if not 2 <= len(options) <= 5:
        raise ValueError(f"{where}: quiz cần 2–5 đáp án, có {len(options)}")
    keys = "ABCDE"[: len(options)]
    items = "".join(
        f'<li data-key="{k}"><span class="key">{k}</span><span class="text">{md_to_html(text)}</span></li>'
        for k, text in zip(keys, options)
    )
    return f'<ol id="options" class="options">{items}</ol>', keys


# ---------------------------------------------------------------- đọc file

def validate(entry: dict, kind: str, where: str):
    missing = [f for f in SCHEMA[kind] if f not in entry]
    if missing:
        raise ValueError(f"{where}: thiếu trường: {', '.join(missing)}")
    unknown = [f for f in entry if f not in SCHEMA[kind] and f not in OPTIONAL]
    if unknown:
        raise ValueError(f"{where}: trường lạ: {', '.join(unknown)}")
    if entry["level"] not in ("core", "basic"):
        raise ValueError(f"{where}: level phải là \"core\" hoặc \"basic\", có {entry['level']!r}")
    topics = entry["topics"]
    if not isinstance(topics, list) or not topics or not all(isinstance(t, str) and t for t in topics):
        raise ValueError(f"{where}: topics phải là mảng chuỗi, ít nhất 1 phần tử")
    if not isinstance(entry.get("pitfall", False), bool):
        raise ValueError(f"{where}: pitfall phải là true / false")
    for field in SCHEMA[kind]:
        value = entry[field]
        if field == "options":
            if not isinstance(value, list) or not all(isinstance(o, str) for o in value):
                raise ValueError(f"{where}: options phải là mảng chuỗi")
        elif field != "topics" and not isinstance(value, str):
            raise ValueError(f"{where}: {field} phải là chuỗi")


def tags_for(section: str, kind: str, entry: dict) -> list[str]:
    tags = [f"section::{section}", f"type::{kind}", f"level::{entry['level']}"]
    if entry.get("pitfall", False):
        tags.append("pitfall")
    tags.extend(f"topic::{t}" for t in entry["topics"])
    return tags


def load_file(path: Path) -> dict:
    try:
        # utf-8-sig: file lưu từ Visual Studio có BOM vẫn đọc được
        return tomllib.loads(path.read_text(encoding="utf-8-sig"))
    except tomllib.TOMLDecodeError as e:
        raise ValueError(f"{path.name}: sai cú pháp TOML: {e}") from e


def load_cards(cards_dir: Path) -> list[Card]:
    files = sorted(cards_dir.glob("*.toml"))
    unknown = [f.stem for f in files if f.stem not in SECTIONS]
    if unknown:
        raise ValueError(f"File chưa khai báo trong SECTIONS: {unknown}")

    cards = []
    seen = {}
    for path in files:
        section = path.stem
        data = load_file(path)
        extra = [k for k in data if k not in SCHEMA]
        if extra:
            raise ValueError(f"{path.name}: bảng lạ: {extra} (chỉ có [[theory]], [[qa]], [[quiz]])")

        for kind in SCHEMA:
            for i, entry in enumerate(data.get(kind, []), start=1):
                where = f"{path.name} {kind} #{i}"
                validate(entry, kind, where)
                key = (entry["term"] if kind == "theory" else entry["q"]).strip()
                if (kind, key) in seen:
                    raise ValueError(f"{where}: trùng với {seen[(kind, key)]}")
                seen[(kind, key)] = where

                try:
                    fields, correct = convert(kind, entry, where)
                except ValueError as e:
                    message = str(e)
                    raise ValueError(message if message.startswith(where) else f"{where}: {message}") from e
                cards.append(Card(section, kind, key, fields, tags_for(section, kind, entry), correct, where))
    return cards


def convert(kind: str, entry: dict, where: str) -> tuple[list[str], str | None]:
    if kind == "theory":
        return [md_to_html(entry["term"]), md_to_html(entry["explain"])], None
    if kind == "qa":
        return [md_to_html(entry["q"]), md_to_html(entry["a"])], None
    options, keys = options_html(entry["options"], where)
    correct = entry["answer"].strip().upper()
    if len(correct) != 1 or correct not in keys:
        raise ValueError(f"{where}: đáp án đúng {correct!r} không nằm trong {list(keys)}")
    return [md_to_html(entry["q"]), options, correct, md_to_html(entry["explain"])], correct


# ---------------------------------------------------------------- chất lượng & thống kê

def by_section(cards: list[Card]) -> dict[str, list[Card]]:
    groups = {}
    for card in cards:
        groups.setdefault(card.section, []).append(card)
    return groups


def check_quality(cards: list[Card]) -> list[str]:
    warnings = []
    for section, items in sorted(by_section(cards).items()):
        lo, hi = TARGETS[section]
        low, high = math.ceil(lo * 0.9), math.floor(hi * 1.1)
        if not low <= len(items) <= high:
            warnings.append(f"WARN {section}: số thẻ {len(items)} ngoài khoảng {low}–{high}")

        core = sum("level::core" in c.tags for c in items) / len(items)
        if not CORE_RATIO[0] <= core <= CORE_RATIO[1]:
            warnings.append(f"WARN {section}: tỉ lệ core {core:.0%} ngoài khoảng 60–70%")

        pitfall = sum("pitfall" in c.tags for c in items) / len(items)
        if not PITFALL_RATIO[0] <= pitfall <= PITFALL_RATIO[1]:
            warnings.append(f"WARN {section}: tỉ lệ pitfall {pitfall:.0%} ngoài khoảng 20–30%")

        basic_theory = sum(c.kind == "theory" and "level::basic" in c.tags for c in items)
        if basic_theory:
            warnings.append(f"WARN {section}: {basic_theory} thẻ theory level basic (theory chỉ dành cho kiến thức core)")

        letters = [c.correct for c in items if c.kind == "quiz"]
        if len(letters) >= 4:
            for letter, count in sorted(Counter(letters).items()):
                if count / len(letters) > MAX_LETTER_SHARE:
                    warnings.append(f"WARN {section}: đáp án {letter} chiếm {count / len(letters):.0%} (> 35%)")

        declared = EXPECTED_TOPICS.get(section, [])
        used = {t[len("topic::"):] for c in items for t in c.tags if t.startswith("topic::")}
        for topic in declared:
            if topic not in used:
                warnings.append(f"WARN {section}: chưa có thẻ cho topic::{topic}")
        if declared:
            for topic in sorted(used - set(declared)):
                warnings.append(f"WARN {section}: topic::{topic} chưa khai báo trong EXPECTED_TOPICS")
    return warnings


def stats(cards: list[Card]) -> list[str]:
    lines = []
    for section, items in sorted(by_section(cards).items()):
        kinds = Counter(c.kind for c in items)
        core = sum("level::core" in c.tags for c in items) / len(items)
        pitfall = sum("pitfall" in c.tags for c in items) / len(items)
        letters = Counter(c.correct for c in items if c.kind == "quiz")
        spread = "-".join(str(letters.get(k, 0)) for k in "ABCD")
        lines.append(
            f"{section}: theory {kinds['theory']} / qa {kinds['qa']} / quiz {kinds['quiz']} = {len(items)}"
            f" · core {core:.0%} · pitfall {pitfall:.0%} · A-B-C-D {spread}"
        )
    lines.append(f"Tổng: {len(cards)} thẻ")
    return lines


# ---------------------------------------------------------------- đóng gói

def build_package(cards: list[Card], output: Path) -> list[genanki.Deck]:
    import templates

    models = {"theory": templates.THEORY_MODEL, "qa": templates.QA_MODEL, "quiz": templates.QUIZ_MODEL}
    labels = {"theory": "1. Theory", "qa": "2. Q&A", "quiz": "3. Quiz"}
    decks = {}

    for card in cards:
        full = f"{ROOT_DECK}::{SECTIONS[card.section]}::{labels[card.kind]}"
        if full not in decks:
            decks[full] = genanki.Deck(1_762_200_000 + zlib.crc32(full.encode("utf-8")) % 1_000_000_000, full)
        flags = ["1" if "pitfall" in card.tags else "", "1" if "level::core" in card.tags else ""]
        decks[full].add_note(genanki.Note(
            model=models[card.kind],
            fields=[*card.fields, section_label(card.section), *flags],
            tags=card.tags,
            guid=card_guid(card),
        ))

    ordered = [decks[name] for name in sorted(decks)]
    genanki.Package(ordered).write_to_file(output)
    return ordered


def main(argv: list[str] | None = None) -> int:
    # Console Windows mặc định cp1252 khi chuyển hướng output → in tiếng Việt bị lỗi
    sys.stdout.reconfigure(encoding="utf-8")
    cards = load_cards(CARDS_DIR)
    build_package(cards, OUTPUT)
    for line in stats(cards):
        print(line)
    for line in check_quality(cards):
        print(line)
    print(f"→ {OUTPUT.name}")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
