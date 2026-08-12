# Blind-side EXAMPLE results

These files show the shape a blind Reviewer returns: a `case_id`, never a `seed_id`.
Resolving them to seeds requires the answer-side `ANON_MAP.json`:

    python tests/review-eval/tools/review_eval.py summarize \
        --results tests/review-eval/examples/results-blind-sample \
        --anon-map tests/review-eval/packages/answer/ANON_MAP.json

Every value here is an EXAMPLE. `model_id` is a placeholder, `wall_clock_seconds` is 0
and no reviewer run happened. They exist only to prove the result schema and the
summariser execute; they are not measurements and must never be reported as results.
