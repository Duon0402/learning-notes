import re
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

import templates

MODELS = [templates.THEORY_MODEL, templates.QA_MODEL, templates.QUIZ_MODEL]


def sides(model):
    t = model.templates[0]
    return t["qfmt"], t["afmt"]


class TemplateTests(unittest.TestCase):
    def test_model_ids_and_names(self):
        self.assertEqual(
            [(m.model_id, m.name) for m in MODELS],
            [
                (1_762_100_001, "Learning Notes Theory"),
                (1_762_100_002, "Learning Notes Q&A"),
                (1_762_100_003, "Learning Notes Quiz"),
            ],
        )

    def test_field_names(self):
        names = [[f["name"] for f in m.fields] for m in MODELS]
        self.assertEqual(names, [
            ["Term", "Explanation", "Section", "Pitfall", "Core"],
            ["Question", "Answer", "Section", "Pitfall", "Core"],
            ["Question", "Options", "Correct", "Explanation", "Section", "Pitfall", "Core"],
        ])

    def test_head_labels(self):
        for model in MODELS:
            front, _ = sides(model)
            for label in ["{{Section}}", "★ Quan trọng", "Cơ bản", "Bẫy"]:
                self.assertIn(label, front, model.name)

    def test_theory_hint(self):
        front, _ = sides(templates.THEORY_MODEL)
        self.assertIn("Tự giải thích trước khi lật", front)

    def test_back_has_recap(self):
        for model in MODELS:
            _, back = sides(model)
            self.assertIn('class="recap"', back, model.name)

    def test_quiz_back_texts(self):
        _, back = sides(templates.QUIZ_MODEL)
        for text in ["Bạn chọn", "Đúng là", "Bạn chưa chọn", "✓", "✗"]:
            self.assertIn(text, back)

    def test_quiz_front_clears_pick_before_listening(self):
        front, _ = sides(templates.QUIZ_MODEL)
        self.assertIn("removeItem", front)
        self.assertIn("window.lnQuizPick = null", front)
        self.assertLess(front.index("removeItem"), front.index("addEventListener"))
        self.assertLess(front.index("window.lnQuizPick = null"), front.index("addEventListener"))

    def test_quiz_back_reads_both_stores(self):
        _, back = sides(templates.QUIZ_MODEL)
        self.assertIn("window.lnQuizPick", back)
        self.assertIn("sessionStorage.getItem", back)

    def test_no_key_bindings(self):
        for model in MODELS:
            for side in sides(model):
                for event in ["keydown", "keypress", "keyup"]:
                    self.assertNotIn(event, side, model.name)

    def test_no_external_resources(self):
        everything = templates.CSS + "".join(s for m in MODELS for s in sides(m))
        for marker in ["http://", "https://", "@import", "url("]:
            self.assertNotIn(marker, everything)

    def test_dark_mode_and_mobile(self):
        css = templates.CSS
        self.assertIn(".nightMode", css)
        self.assertIn(".night_mode", css)
        media = css[css.index("@media (max-width"):]
        card_rule = re.search(r"\.card\s*\{[^}]*font-size:\s*(\d+)px", media)
        self.assertIsNotNone(card_rule)
        self.assertGreaterEqual(int(card_rule.group(1)), 17)

    def test_pre_keeps_indent(self):
        self.assertRegex(templates.CSS, r"pre\s*\{[^}]*white-space:\s*pre")

    def test_options_touch_target(self):
        self.assertRegex(templates.CSS, r"\.options li\s*\{[^}]*min-height:\s*44px")

    def test_all_models_share_css(self):
        for model in MODELS:
            self.assertEqual(model.css, templates.CSS)


if __name__ == "__main__":
    unittest.main()
