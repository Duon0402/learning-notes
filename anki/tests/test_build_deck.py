import io
import sys
import tempfile
import unittest
import zlib
from pathlib import Path
from unittest import mock

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

import genanki

import build_deck

SECTION = "01-csharp-basics"

THEORY = '''
[[theory]]
term = "CLR"
explain = "Runtime của .NET"
level = "core"
topics = ["dotnet-runtime"]
'''

QA = '''
[[qa]]
q = "Vì sao?"
a = "Vì vậy"
level = "basic"
topics = ["x"]
'''


def quiz(q="Chọn?", options='["x", "y", "z", "w"]', answer="B", level="core", extra=""):
    return f'''
[[quiz]]
q = "{q}"
options = {options}
answer = "{answer}"
explain = "Giải thích"
level = "{level}"
topics = ["x"]
{extra}
'''


def write(cards_dir: Path, section: str, text: str, encoding="utf-8", newline=None):
    with open(cards_dir / f"{section}.toml", "a", encoding=encoding, newline=newline) as f:
        f.write(text)


class BuildDeckTestCase(unittest.TestCase):
    def setUp(self):
        self._tmp = tempfile.TemporaryDirectory()
        self.cards = Path(self._tmp.name) / "cards"
        self.cards.mkdir()

    def tearDown(self):
        self._tmp.cleanup()

    def load(self):
        return build_deck.load_cards(self.cards)


class MarkdownTests(unittest.TestCase):
    def test_inline_code_is_escaped(self):
        self.assertEqual(build_deck.md_to_html("`List<int>` & co"), "<code>List&lt;int&gt;</code> &amp; co")

    def test_bold(self):
        self.assertEqual(build_deck.md_to_html("**IEnumerable:** RAM"), "<b>IEnumerable:</b> RAM")

    def test_bullet_list_with_intro(self):
        html = build_deck.md_to_html("Gồm:\n- a\n- `b`")
        self.assertEqual(html, "<p>Gồm:</p><ul><li>a</li><li><code>b</code></li></ul>")

    def test_ordered_list(self):
        self.assertEqual(build_deck.md_to_html("1. a\n2. b"), "<ol><li>a</li><li>b</li></ol>")

    def test_paragraphs_and_line_break(self):
        self.assertEqual(build_deck.md_to_html("a\nb\n\nc"), "<p>a<br>b</p><p>c</p>")

    def test_single_line_has_no_paragraph(self):
        self.assertEqual(build_deck.md_to_html("  một dòng  "), "một dòng")

    def test_fenced_block_keeps_indent(self):
        html = build_deck.md_to_html("```\nif (x)\n    y<1;\n```")
        self.assertEqual(html, "<pre>if (x)\n    y&lt;1;</pre>")

    def test_code_span_protects_markup(self):
        self.assertEqual(build_deck.md_to_html("`a || **b**`"), "<code>a || **b**</code>")

    def test_table_with_header(self):
        html = build_deck.md_to_html("Bảng:\n\n| A | **B** |\n|---|---|\n| `x \\| y` | 2 |")
        self.assertEqual(
            html,
            "<p>Bảng:</p><table><thead><tr><th>A</th><th><b>B</b></th></tr></thead>"
            "<tbody><tr><td><code>x \\| y</code></td><td>2</td></tr></tbody></table>",
        )

    def test_table_keeps_pipe_inside_code(self):
        html = build_deck.md_to_html("| `a || b` | c |")
        self.assertEqual(html, "<table><tbody><tr><td><code>a || b</code></td><td>c</td></tr></tbody></table>")


class LoadCardsTests(BuildDeckTestCase):
    def test_theory_qa_quiz_loaded(self):
        write(self.cards, SECTION, THEORY + QA + quiz(extra="pitfall = true"))

        cards = self.load()

        self.assertEqual(sorted(c.kind for c in cards), ["qa", "quiz", "theory"])
        q = next(c for c in cards if c.kind == "quiz")
        self.assertEqual(q.correct, "B")
        for tag in ["section::01-csharp-basics", "type::quiz", "level::core", "pitfall", "topic::x"]:
            self.assertIn(tag, q.tags)
        theory = next(c for c in cards if c.kind == "theory")
        self.assertNotIn("pitfall", theory.tags)

    def test_invalid_toml_raises_with_file(self):
        write(self.cards, SECTION, "[[qa]\nq = ")
        with self.assertRaisesRegex(ValueError, "01-csharp-basics.toml"):
            self.load()

    def test_missing_field_raises(self):
        write(self.cards, SECTION, '[[qa]]\nq = "Hỏi?"\nlevel = "core"\ntopics = ["x"]\n')
        with self.assertRaisesRegex(ValueError, r"01-csharp-basics.toml qa #1.*\ba\b"):
            self.load()

    def test_unknown_field_raises(self):
        write(self.cards, SECTION, QA.replace('level = "basic"', 'level = "basic"\nlevle = "x"'))
        with self.assertRaisesRegex(ValueError, "levle"):
            self.load()

    def test_level_must_be_core_or_basic(self):
        write(self.cards, SECTION, QA.replace('"basic"', '"hard"'))
        with self.assertRaisesRegex(ValueError, "core"):
            self.load()

    def test_topics_required(self):
        write(self.cards, SECTION, QA.replace('["x"]', "[]"))
        with self.assertRaisesRegex(ValueError, "topics"):
            self.load()

    def test_quiz_option_count(self):
        for options in ['["x"]', '["a", "b", "c", "d", "e", "f"]']:
            with self.subTest(options=options):
                (self.cards / f"{SECTION}.toml").unlink(missing_ok=True)
                write(self.cards, SECTION, quiz(options=options, answer="A"))
                with self.assertRaisesRegex(ValueError, "2–5"):
                    self.load()

    def test_quiz_answer_out_of_range(self):
        write(self.cards, SECTION, quiz(options='["x", "y", "z"]', answer="D"))
        with self.assertRaises(ValueError):
            self.load()

    def test_option_with_pipes_stays_one_option(self):
        write(self.cards, SECTION, quiz(options='["`a || b`", "y"]', answer="A"))
        html = self.load()[0].fields[1]
        self.assertEqual(html.count("<li"), 2)
        self.assertIn("<code>a || b</code>", html)

    def test_odd_backtick_raises_with_location(self):
        write(self.cards, SECTION, QA.replace("Vì vậy", "Dùng `List<int> nhé"))
        with self.assertRaisesRegex(ValueError, r"01-csharp-basics.toml qa #1.*`"):
            self.load()

    def test_fenced_block_backticks_allowed(self):
        write(self.cards, SECTION, QA.replace('a = "Vì vậy"', 'a = """\n```\nx\n```\n"""'))
        self.assertEqual(self.load()[0].fields[1], "<pre>x</pre>")

    def test_duplicate_key_raises(self):
        write(self.cards, SECTION, QA)
        write(self.cards, "02-linq-async", QA)
        with self.assertRaisesRegex(ValueError, "trùng"):
            self.load()

    def test_unknown_file_raises(self):
        write(self.cards, "99-x", QA)
        with self.assertRaisesRegex(ValueError, "99-x"):
            self.load()

    def test_bom_and_crlf_accepted(self):
        write(self.cards, SECTION, QA, encoding="utf-8-sig", newline="\r\n")
        card = self.load()[0]
        self.assertEqual(card.key, "Vì sao?")
        self.assertEqual(card.fields[1], "Vì vậy")

    def test_guid_stable_and_prefixed(self):
        write(self.cards, SECTION, QA)
        first = self.load()[0]
        (self.cards / f"{SECTION}.toml").unlink()
        write(self.cards, SECTION, QA.replace('"Vì sao?"', '"  Vì sao?  "').replace("Vì vậy", "Đáp khác"))
        second = self.load()[0]

        expected = genanki.guid_for("technical|qa|Vì sao?")
        self.assertEqual(build_deck.card_guid(first), expected)
        self.assertEqual(build_deck.card_guid(second), expected)

    def test_section_label(self):
        self.assertEqual(build_deck.section_label("02-linq-async"), "02 · LINQ & Async")


class QualityTests(BuildDeckTestCase):
    def quizzes(self, letters, level="core"):
        return "".join(quiz(q=f"Câu {i}?", answer=letter, level=level) for i, letter in enumerate(letters))

    def warnings(self):
        return build_deck.check_quality(self.load())

    def test_quality_warns_count_out_of_range(self):
        write(self.cards, SECTION, self.quizzes("ABC"))
        self.assertTrue(any(SECTION in w and "số thẻ" in w for w in self.warnings()))

    def test_quality_warns_letter_over_35(self):
        write(self.cards, SECTION, self.quizzes("AAAA"))
        self.assertTrue(any("35%" in w for w in self.warnings()))

    def test_quality_no_letter_warning_when_balanced(self):
        write(self.cards, SECTION, self.quizzes("ABCD"))
        self.assertFalse(any("35%" in w for w in self.warnings()))

    def test_quality_warns_core_ratio(self):
        write(self.cards, SECTION, self.quizzes("ABCD", level="basic"))
        self.assertTrue(any("core" in w for w in self.warnings()))

    def test_quality_warns_pitfall_ratio(self):
        write(self.cards, SECTION, self.quizzes("ABCD"))
        self.assertTrue(any("pitfall" in w for w in self.warnings()))

    def test_quality_no_pitfall_warning_in_range(self):
        text = self.quizzes("ABCD").replace('topics = ["x"]', 'topics = ["x"]\npitfall = true', 1)
        write(self.cards, SECTION, text)
        self.assertFalse(any("pitfall" in w for w in self.warnings()))

    def test_quality_warns_basic_theory(self):
        write(self.cards, SECTION, THEORY.replace('level = "core"', 'level = "basic"') + self.quizzes("ABCD"))
        self.assertTrue(any("theory level basic" in w for w in self.warnings()))

    def test_quality_no_basic_theory_warning_for_core(self):
        write(self.cards, SECTION, THEORY + self.quizzes("ABCD"))
        self.assertFalse(any("theory level basic" in w for w in self.warnings()))

    def test_quality_warns_missing_topic(self):
        write(self.cards, SECTION, self.quizzes("ABCD"))
        with mock.patch.dict(build_deck.EXPECTED_TOPICS, {SECTION: ["dotnet-runtime", "x"]}):
            warnings = self.warnings()
        self.assertTrue(all(w.startswith("WARN ") for w in warnings))
        self.assertTrue(any("topic::dotnet-runtime" in w for w in warnings), warnings)
        self.assertFalse(any("topic::x" in w for w in warnings), warnings)

    def test_quality_warns_topic_not_declared(self):
        write(self.cards, SECTION, self.quizzes("ABCD"))
        with mock.patch.dict(build_deck.EXPECTED_TOPICS, {SECTION: ["other"]}):
            warnings = self.warnings()
        self.assertTrue(any("topic::x" in w and "chưa khai báo" in w for w in warnings), warnings)

    def test_stats_has_line_per_section(self):
        write(self.cards, SECTION, self.quizzes("ABCD"))
        lines = build_deck.stats(self.load())
        self.assertTrue(any(SECTION in line for line in lines), lines)


class MainTests(BuildDeckTestCase):
    def test_main_prints_vietnamese_on_cp1252_console(self):
        write(self.cards, SECTION, QA)
        console = io.TextIOWrapper(io.BytesIO(), encoding="cp1252")
        output = Path(self._tmp.name) / "out.apkg"
        with mock.patch.object(build_deck, "CARDS_DIR", self.cards), \
                mock.patch.object(build_deck, "OUTPUT", output), \
                mock.patch.object(sys, "stdout", console):
            self.assertEqual(build_deck.main([]), 0)
        self.assertTrue(output.exists())


class PackageTests(BuildDeckTestCase):
    def test_deck_names_and_ids(self):
        write(self.cards, SECTION, quiz())
        output = Path(self._tmp.name) / "out.apkg"

        decks = build_deck.build_package(self.load(), output)

        name = "Technical::01. C# Basics::3. Quiz"
        deck = next(d for d in decks if d.name == name)
        self.assertEqual(deck.deck_id, 1_762_200_000 + zlib.crc32(name.encode("utf-8")) % 1_000_000_000)
        self.assertTrue(output.exists())


if __name__ == "__main__":
    unittest.main()
