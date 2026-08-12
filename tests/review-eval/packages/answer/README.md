# Answer package — DO NOT HAND THIS TO A REVIEWER

Contains, per case: the seed definition (expected findings, severity, category,
acceptable evidence, common false positives) and the clean baseline source.
`ANON_MAP.json` maps every `CASE-XXXXXXXX` back to its seed id and carries the salt.

Giving any part of this tree — including `ANON_MAP.json` alone — to a blind Reviewer
invalidates the evaluation. Only `packages/blind/` may be handed over.

Regenerate with:

    python tests/review-eval/tools/review_eval.py package \
        --blind-out <blind-dir> --answer-out <answer-dir> [--salt <salt>]
