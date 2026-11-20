"""Giao diện thẻ: CSS dùng chung + 3 note type (Theory / Q&A / Quiz).

Yêu cầu (spec mục 3.6):
- đọc tốt trên điện thoại và máy tính, light + dark mode, không tải tài nguyên ngoài;
- mặt sau nhắc lại câu hỏi dạng thu gọn (.recap) rồi mới đến đáp án;
- quiz chọn A/B/C/D bằng chạm / bấm, mặt sau đánh dấu ✓ / ✗ (không chỉ dựa vào màu);
- không bắt phím: phím 1–4 là phím chấm điểm của Anki.
"""

import genanki

CSS = """
.card {
  --bg: #f4f6fb; --panel: #ffffff; --text: #1f2430; --muted: #6b7385; --accent: #3b6cf6;
  --soft: #eef3ff; --code-bg: #eceff5; --code-text: #b4235a; --border: #e1e5ee;
  --ok: #15803d; --ok-bg: #e8f7ee; --bad: #dc2626; --bad-bg: #fdecec;
  --theory: #7c3aed; --qa: #3b6cf6; --quiz: #0d9488;
  margin: 0; padding: 24px 16px; background: var(--bg); color: var(--text);
  font-family: "Segoe UI", system-ui, -apple-system, Roboto, "Helvetica Neue", Arial, sans-serif;
  font-size: 19px; line-height: 1.6; text-align: left;
}
.card.nightMode, .nightMode .card, .night_mode .card {
  --bg: #16181d; --panel: #1f232b; --text: #e6e8ee; --muted: #9aa2b4; --accent: #7c9cff;
  --soft: #232a3a; --code-bg: #2b303b; --code-text: #ff8fb8; --border: #343b4a;
  --ok: #4ade80; --ok-bg: #16301f; --bad: #f87171; --bad-bg: #3a1c1c;
  --theory: #a78bfa; --qa: #7c9cff; --quiz: #2dd4bf;
}
.wrap {
  max-width: 680px; margin: 0 auto; padding: 22px 26px; background: var(--panel);
  border: 1px solid var(--border); border-radius: 14px; box-shadow: 0 6px 24px rgba(15, 23, 42, .08);
}
.head { display: flex; flex-wrap: wrap; align-items: center; gap: 6px 8px; margin-bottom: 14px; }
.section-name { font-size: 12px; font-weight: 700; letter-spacing: .06em; text-transform: uppercase;
                color: var(--muted); margin-right: auto; }
.badge { font-size: 11px; font-weight: 700; letter-spacing: .04em; padding: 2px 9px; border-radius: 999px; }
.kind { color: #fff; text-transform: uppercase; }
.kind-theory { background: var(--theory); }
.kind-qa { background: var(--qa); }
.kind-quiz { background: var(--quiz); }
.level-core { background: #e11d48; color: #fff; }
.level-basic { color: var(--muted); border: 1px solid var(--border); }
.pitfall { background: #f59e0b; color: #1f2430; }
.term { font-size: 26px; font-weight: 700; text-align: center; padding: 18px 0 10px; }
.question { font-size: 21px; font-weight: 600; }
.hint { margin-top: 14px; text-align: center; color: var(--muted); font-size: 14px; }
.recap { font-size: 16px; color: var(--muted); }
.recap .term { font-size: 18px; padding: 0; text-align: left; }
.recap .question { font-size: 16px; font-weight: 600; }
hr.divider { border: 0; border-top: 1px solid var(--border); margin: 14px 0; }
hr#answer { display: none; }
.answer { padding: 14px 16px; background: var(--soft); border-left: 4px solid var(--accent); border-radius: 8px; }
.answer-theory { border-left-color: var(--theory); }
.answer-quiz { border-left-color: var(--quiz); }
.answer p { margin: 0 0 8px; }
.answer p:last-child { margin-bottom: 0; }
ul, ol { margin: 4px 0; padding-left: 22px; }
li { margin: 3px 0; }
li::marker { color: var(--muted); }
b { color: var(--accent); }
code { font-family: "Cascadia Code", Consolas, "SF Mono", Menlo, "Courier New", monospace; font-size: .88em;
       color: var(--code-text); background: var(--code-bg); padding: 1px 6px; border-radius: 5px; }
pre { font-family: "Cascadia Code", Consolas, "SF Mono", Menlo, "Courier New", monospace; font-size: .85em;
      white-space: pre; overflow-x: auto; background: var(--code-bg); padding: 10px 12px; border-radius: 8px; }
table { border-collapse: collapse; margin: 8px 0; font-size: .92em; display: block; overflow-x: auto; }
th, td { border: 1px solid var(--border); padding: 5px 9px; text-align: left; vertical-align: top; }
th { background: var(--soft); }
.options { list-style: none; padding: 0; margin: 16px 0 0; }
.options li { display: flex; align-items: center; gap: 12px; min-height: 44px; margin: 8px 0; padding: 8px 14px;
              border: 1px solid var(--border); border-radius: 10px; cursor: pointer; }
.options li .key { flex: none; display: inline-flex; align-items: center; justify-content: center;
                   width: 28px; height: 28px; border-radius: 50%; font-weight: 700; font-size: 15px;
                   color: var(--quiz); border: 2px solid var(--quiz); }
.options li .mark { flex: none; margin-left: auto; font-weight: 700; }
.options li.picked { border-color: var(--accent); background: var(--soft); }
.options li.picked .key { background: var(--accent); border-color: var(--accent); color: #fff; }
.options li.correct { border-color: var(--ok); background: var(--ok-bg); }
.options li.correct .key { background: var(--ok); border-color: var(--ok); color: #fff; }
.options li.correct .mark { color: var(--ok); }
.options li.wrong { border-color: var(--bad); background: var(--bad-bg); }
.options li.wrong .key { background: var(--bad); border-color: var(--bad); color: #fff; }
.options li.wrong .mark { color: var(--bad); }
.verdict { margin: 14px 0; font-weight: 700; }
.verdict.ok { color: var(--ok); }
.verdict.bad { color: var(--bad); }
@media (max-width: 480px) {
  .card { padding: 10px 6px; font-size: 17px; }
  .wrap { padding: 16px 14px; border-radius: 12px; }
  .term { font-size: 22px; }
  .question { font-size: 18px; }
}
"""

HEAD = """<div class="head">
  <span class="section-name">{{Section}}</span>
  <span class="badge kind kind-%s">%s</span>
  {{#Core}}<span class="badge level-core">★ Quan trọng</span>{{/Core}}
  {{^Core}}<span class="badge level-basic">Cơ bản</span>{{/Core}}
  {{#Pitfall}}<span class="badge pitfall">⚠ Bẫy</span>{{/Pitfall}}
</div>"""


def wrap(kind: str, label: str, body: str) -> str:
    return '<div class="wrap">' + HEAD % (kind, label) + body + "</div>"


THEORY_MODEL = genanki.Model(
    1_762_100_001,
    "Technical Theory",
    fields=[{"name": "Term"}, {"name": "Explanation"}, {"name": "Section"}, {"name": "Pitfall"}, {"name": "Core"}],
    templates=[{
        "name": "Theory",
        "qfmt": wrap("theory", "Theory",
                     '<div class="term">{{Term}}</div><div class="hint">Tự giải thích trước khi lật</div>'),
        "afmt": wrap("theory", "Theory",
                     '<div class="recap"><div class="term">{{Term}}</div></div><hr class="divider">'
                     '<div class="answer answer-theory">{{Explanation}}</div>'),
    }],
    css=CSS,
)

QA_MODEL = genanki.Model(
    1_762_100_002,
    "Technical Q&A",
    fields=[{"name": "Question"}, {"name": "Answer"}, {"name": "Section"}, {"name": "Pitfall"}, {"name": "Core"}],
    templates=[{
        "name": "Q&A",
        "qfmt": wrap("qa", "Q&amp;A",
                     '<div class="question">{{Question}}</div><div class="hint">Trả lời thành lời trước khi lật</div>'),
        "afmt": wrap("qa", "Q&amp;A",
                     '<div class="recap"><div class="question">{{Question}}</div></div><hr class="divider">'
                     '<div class="answer">{{Answer}}</div>'),
    }],
    css=CSS,
)

# Lựa chọn được ghi vào cả window (desktop / AnkiMobile giữ webview giữa hai mặt)
# lẫn sessionStorage (AnkiDroid) để mặt sau đọc được trên mọi nền tảng.
QUIZ_FRONT_SCRIPT = """<script>
(function () {
  window.lnQuizPick = null;
  try { sessionStorage.removeItem("ln-quiz-pick"); } catch (e) {}
  var list = document.getElementById("options");
  if (!list) return;
  var items = list.querySelectorAll("li");
  items.forEach(function (li) {
    li.addEventListener("click", function () {
      items.forEach(function (x) { x.classList.remove("picked"); });
      li.classList.add("picked");
      window.lnQuizPick = li.dataset.key;
      try { sessionStorage.setItem("ln-quiz-pick", li.dataset.key); } catch (e) {}
    });
  });
})();
</script>"""

QUIZ_BACK_SCRIPT = """<script>
(function () {
  var list = document.getElementById("options");
  var correct = (document.getElementById("correct-key").textContent || "").trim();
  if (!list || !correct) return;
  var picked = window.lnQuizPick || null;
  if (!picked) { try { picked = sessionStorage.getItem("ln-quiz-pick"); } catch (e) {} }
  list.querySelectorAll("li").forEach(function (li) {
    var mark = document.createElement("span");
    mark.className = "mark";
    if (li.dataset.key === correct) { li.classList.add("correct"); mark.textContent = "✓"; li.appendChild(mark); }
    else if (li.dataset.key === picked) { li.classList.add("wrong"); mark.textContent = "✗"; li.appendChild(mark); }
  });
  var verdict = document.getElementById("verdict");
  if (!picked) {
    verdict.textContent = "Bạn chưa chọn · Đúng là " + correct;
    verdict.className = "verdict";
  } else if (picked === correct) {
    verdict.textContent = "✓ Bạn chọn " + picked + " · Đúng";
    verdict.className = "verdict ok";
  } else {
    verdict.textContent = "✗ Bạn chọn " + picked + " · Đúng là " + correct;
    verdict.className = "verdict bad";
  }
})();
</script>"""

QUIZ_MODEL = genanki.Model(
    1_762_100_003,
    "Technical Quiz",
    fields=[
        {"name": "Question"}, {"name": "Options"}, {"name": "Correct"},
        {"name": "Explanation"}, {"name": "Section"}, {"name": "Pitfall"}, {"name": "Core"},
    ],
    templates=[{
        "name": "Quiz",
        "qfmt": wrap("quiz", "Quiz",
                     '<div class="question">{{Question}}</div>{{Options}}'
                     '<div class="hint">Chạm chọn một đáp án rồi lật thẻ</div>') + QUIZ_FRONT_SCRIPT,
        "afmt": wrap("quiz", "Quiz",
                     '<div class="recap"><div class="question">{{Question}}</div></div>{{Options}}'
                     '<div id="verdict" class="verdict"></div>'
                     '<span id="correct-key" hidden>{{Correct}}</span>'
                     '<div class="answer answer-quiz">{{Explanation}}</div>') + QUIZ_BACK_SCRIPT,
    }],
    css=CSS,
)
