# Matching evaluation results

_Generated on 2026-11-27 09:01 UTC by the matching evaluation tool (since removed from the repository) with a deterministic synthetic dataset (seed 20261127)._

> **Read this first.** All figures come from a **synthetic, programmatically generated** dataset (no human-written or real reports). They show how the scoring model behaves on the variation the generator encodes; they are **not** evidence of real-world performance. A candidate match is a suggestion for human review and never a determination of ownership.

## Dataset

| Item | Count |
|---|---:|
| Lost reports | 210 |
| Found reports | 210 |
| Genuine (ground-truth) pairs | 120 |
| Unpaired lost / found (negatives) | 60 / 60 |
| Hard-negative pairs (same category, place, colour and ~day; different object) | 30 |
| Genuine pairs with a shared unique identifier | 1 |
| All lost × found pairs | 44,100 |
| Pairs compared after blocking (category group + date window) | 1,353 (3.1%) |
| Genuine pairs excluded by blocking | 0 |

Generator variation per genuine pair: independent lost/found author templates with different nouns and phrasing; colour synonyms (e.g. navy/dark blue); brand omitted (15% lost, 40% found) or transposition typo (20% of found brands); attributes randomly omitted; date offset 0–3 d (60%), 4–10 d (25%), 11–25 d (12%), found 1 day before loss (3%); found place identical (50%), another place in the same area (30%), unrelated (10%) or missing (10%); 12% of found reports use a sibling category; coordinates missing for ~30% of lost and ~20% of found reports.

## Proposal configuration (weights 0.30 / 0.20 / 0.20 / 0.15 / 0.15) across thresholds

Metric definitions follow proposal Table 8. Top-k = share of genuine pairs whose counterpart appears within the first k *presented* (above-threshold) candidates of the lost report. Accuracy is shown only for completeness; it is dominated by true negatives.

| θ | Precision | Recall | F1 | F2 | FPR | Accuracy | Top-1 | Top-3 | Top-5 | TP | FP | FN | Mean shown/lost |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 0.30 | 0.139 | 1.000 | 0.243 | 0.446 | 0.01696 | 0.9831 | 0.942 | 0.992 | 1.000 | 120 | 746 | 0 | 4.12 |
| 0.35 | 0.177 | 1.000 | 0.301 | 0.519 | 0.01266 | 0.9874 | 0.942 | 0.992 | 1.000 | 120 | 557 | 0 | 3.22 |
| 0.40 | 0.232 | 1.000 | 0.376 | 0.601 | 0.00905 | 0.9910 | 0.942 | 0.992 | 1.000 | 120 | 398 | 0 | 2.47 |
| 0.45 | 0.299 | 1.000 | 0.460 | 0.680 | 0.00641 | 0.9936 | 0.942 | 0.992 | 1.000 | 120 | 282 | 0 | 1.91 |
| 0.50 | 0.372 | 0.992 | 0.541 | 0.744 | 0.00457 | 0.9954 | 0.933 | 0.983 | 0.992 | 119 | 201 | 1 | 1.52 |
| 0.55 | 0.474 | 0.975 | 0.638 | 0.805 | 0.00296 | 0.9970 | 0.925 | 0.975 | 0.975 | 117 | 130 | 3 | 1.18 |
| 0.60 | 0.568 | 0.908 | 0.699 | 0.811 | 0.00189 | 0.9979 | 0.867 | 0.908 | 0.908 | 109 | 83 | 11 | 0.91 |
| 0.65 | 0.635 | 0.842 | 0.724 | 0.790 | 0.00132 | 0.9983 | 0.817 | 0.842 | 0.842 | 101 | 58 | 19 | 0.76 |
| 0.70 | 0.669 | 0.725 | 0.696 | 0.713 | 0.00098 | 0.9983 | 0.708 | 0.725 | 0.725 | 87 | 43 | 33 | 0.62 |
| 0.75 | 0.714 | 0.583 | 0.642 | 0.606 | 0.00064 | 0.9982 | 0.567 | 0.583 | 0.583 | 70 | 28 | 50 | 0.47 |
| 0.80 | 0.761 | 0.425 | 0.545 | 0.466 | 0.00036 | 0.9981 | 0.417 | 0.425 | 0.425 | 51 | 16 | 69 | 0.32 |

## Grid search

3,876 weight vectors (each weight 0.05–0.80 in steps of 0.05, summing to 1) × 11 thresholds (0.30–0.80) = 42,636 configurations. Full results: `grid-results.csv`.

### Top 10 by F1

| w_text | w_cat | w_loc | w_attr | w_date | θ | Precision | Recall | F1 | F2 | Top-1 | Top-3 |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 0.35 | 0.15 | 0.15 | 0.25 | 0.10 | 0.65 | 0.691 | 0.800 | 0.741 | 0.775 | 0.775 | 0.800 |
| 0.40 | 0.10 | 0.15 | 0.20 | 0.15 | 0.65 | 0.705 | 0.775 | 0.738 | 0.760 | 0.750 | 0.775 |
| 0.50 | 0.05 | 0.20 | 0.10 | 0.15 | 0.60 | 0.681 | 0.800 | 0.736 | 0.773 | 0.775 | 0.800 |
| 0.45 | 0.10 | 0.20 | 0.20 | 0.05 | 0.60 | 0.658 | 0.833 | 0.735 | 0.791 | 0.783 | 0.825 |
| 0.50 | 0.05 | 0.15 | 0.10 | 0.20 | 0.60 | 0.676 | 0.800 | 0.733 | 0.772 | 0.775 | 0.800 |
| 0.40 | 0.10 | 0.10 | 0.20 | 0.20 | 0.65 | 0.694 | 0.775 | 0.732 | 0.757 | 0.750 | 0.775 |
| 0.45 | 0.15 | 0.15 | 0.10 | 0.15 | 0.65 | 0.694 | 0.775 | 0.732 | 0.757 | 0.758 | 0.775 |
| 0.55 | 0.05 | 0.15 | 0.10 | 0.15 | 0.60 | 0.694 | 0.775 | 0.732 | 0.757 | 0.758 | 0.775 |
| 0.35 | 0.15 | 0.15 | 0.15 | 0.20 | 0.65 | 0.669 | 0.808 | 0.732 | 0.776 | 0.783 | 0.808 |
| 0.60 | 0.05 | 0.10 | 0.15 | 0.10 | 0.60 | 0.714 | 0.750 | 0.732 | 0.743 | 0.725 | 0.742 |

### Recall-first: highest precision with recall ≥ 0.90

The proposal argues for favouring recall (a missed match may mean an item is never recovered) without flooding users with weak suggestions (§6.3).

| w_text | w_cat | w_loc | w_attr | w_date | θ | Precision | Recall | F1 | F2 | Top-1 | Top-3 |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 0.40 | 0.15 | 0.20 | 0.05 | 0.20 | 0.60 | 0.599 | 0.908 | 0.722 | 0.823 | 0.867 | 0.908 |
| 0.30 | 0.15 | 0.25 | 0.15 | 0.15 | 0.60 | 0.593 | 0.900 | 0.715 | 0.816 | 0.850 | 0.900 |
| 0.20 | 0.20 | 0.25 | 0.15 | 0.20 | 0.65 | 0.592 | 0.908 | 0.717 | 0.821 | 0.858 | 0.908 |
| 0.25 | 0.25 | 0.15 | 0.15 | 0.20 | 0.65 | 0.586 | 0.908 | 0.712 | 0.818 | 0.875 | 0.908 |
| 0.30 | 0.15 | 0.20 | 0.15 | 0.20 | 0.60 | 0.584 | 0.900 | 0.708 | 0.812 | 0.867 | 0.900 |
| 0.35 | 0.15 | 0.20 | 0.10 | 0.20 | 0.60 | 0.581 | 0.925 | 0.714 | 0.827 | 0.883 | 0.925 |
| 0.50 | 0.10 | 0.20 | 0.05 | 0.15 | 0.55 | 0.580 | 0.908 | 0.708 | 0.816 | 0.858 | 0.908 |
| 0.15 | 0.35 | 0.20 | 0.15 | 0.15 | 0.70 | 0.578 | 0.900 | 0.704 | 0.810 | 0.867 | 0.900 |
| 0.20 | 0.25 | 0.15 | 0.20 | 0.20 | 0.65 | 0.578 | 0.900 | 0.704 | 0.810 | 0.858 | 0.900 |
| 0.25 | 0.25 | 0.25 | 0.10 | 0.15 | 0.65 | 0.578 | 0.900 | 0.704 | 0.810 | 0.858 | 0.900 |

Best F2 (recall-weighted) configuration: w_text 0.15, w_cat 0.25, w_loc 0.20, w_attr 0.15, w_date 0.25, θ 0.65 → P 0.552, R 0.967, F1 0.703, F2 0.841.

## Component ablation (research question 2)

Each row removes one component (its weight set to 0 and the remaining proposal weights renormalised) and reports the best threshold by F1.

| Configuration | best θ | Precision | Recall | F1 | F2 | FPR | Accuracy | Top-1 | Top-3 | Top-5 | TP | FP | FN | Mean shown/lost |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| All components (proposal weights) | 0.65 | 0.635 | 0.842 | 0.724 | 0.790 | 0.00132 | 0.9983 | 0.817 | 0.842 | 0.842 | 101 | 58 | 19 | 0.76 |
| Without text | 0.80 | 0.669 | 0.708 | 0.688 | 0.700 | 0.00095 | 0.9983 | 0.692 | 0.708 | 0.708 | 85 | 42 | 35 | 0.60 |
| Without category | 0.60 | 0.640 | 0.800 | 0.711 | 0.762 | 0.00123 | 0.9982 | 0.775 | 0.800 | 0.800 | 96 | 54 | 24 | 0.71 |
| Without location | 0.65 | 0.565 | 0.800 | 0.662 | 0.738 | 0.00168 | 0.9978 | 0.758 | 0.800 | 0.800 | 96 | 74 | 24 | 0.81 |
| Without attributes | 0.65 | 0.575 | 0.867 | 0.691 | 0.787 | 0.00175 | 0.9979 | 0.817 | 0.867 | 0.867 | 104 | 77 | 16 | 0.86 |
| Without date | 0.65 | 0.625 | 0.792 | 0.699 | 0.752 | 0.00130 | 0.9981 | 0.742 | 0.783 | 0.792 | 95 | 57 | 25 | 0.72 |
| Text only | 0.45 | 0.462 | 0.767 | 0.577 | 0.677 | 0.00243 | 0.9969 | 0.692 | 0.767 | 0.767 | 92 | 107 | 28 | 0.95 |

## Matching response time (NFR-01)

In-process engine time per new report (tokenisation, TF-IDF, component scoring, ranking), excluding database access, measured on the machine that ran this harness (12 logical CPUs, .NET 10.0.15).

| Candidate pool | Queries | Mean (ms) | p95 (ms) | Max (ms) |
|---|---:|---:|---:|---:|
| 210 found reports | 210 | 0.86 | 1.98 | 2.59 |
| 10,500 found reports (pool replicated ×50, dates shifted) | 60 | 18.28 | 53.67 | 70.44 |

Pre-computing component scores for the whole dataset took 192 ms. In the API, matching runs in a background job after the report is saved, so it does not delay submission; in production the candidate set is additionally pre-filtered in SQL by the blocking index.

## Failure analysis (proposal configuration, θ = 0.55)

Totals: TP 117, FP 130, FN 3.

### Examples of missed genuine pairs (false negatives)

| Lost title | Found title | Score | S_cat | S_text | S_loc | S_date | S_attr | Likely cause |
|---|---|---:|---:|---:|---:|---:|---:|---|
| Violet student card | campus card | 0.55 | 1.00 | 0.30 | 1.00 | 0.37 | 0.00 | large date gap |
| Pink unbranded billfold | Rose wallet found | 0.55 | 1.00 | 0.34 | n/a | 0.90 | 0.00 | attributes disagree (e.g. typo/omission) |
| Lost hat | Uniqlo hat | 0.49 | 1.00 | 0.50 | 0.00 | 0.43 | n/a | different or distant place |

### Examples of false suggestions (false positives)

| Lost title | Found title | Role | Score | S_cat | S_text | S_loc | S_date | S_attr |
|---|---|---|---:|---:|---:|---:|---:|---:|
| Lost keyring with keys | Volkswgaen car key | hard-negative | 0.58 | 0.50 | 0.46 | 0.56 | 0.53 | 1.00 |
| Dark blue Penguin paperback | Navy notepad found | unpaired | 0.66 | 0.50 | 0.37 | 1.00 | 0.70 | 1.00 |
| Dark blue Penguin paperback | Maroon textbook found | hard-negative | 0.64 | 1.00 | 0.43 | 1.00 | 0.07 | 0.67 |
| Dark Xiaomi cellphone | smartphone found | genuine | 0.62 | 1.00 | 0.44 | n/a | 0.50 | n/a |
| Lost rucksack (JanSport) | rucksack | unpaired | 0.74 | 1.00 | 0.62 | 0.92 | 0.13 | 1.00 |
| Green bank card | id card | genuine | 0.57 | 0.50 | 0.37 | 0.53 | 0.67 | 1.00 |
| Lost national id | Found debit card | genuine | 0.62 | 0.50 | 0.23 | 0.81 | 0.97 | 1.00 |
| Lost national id | Cream national id found | unpaired | 0.59 | 1.00 | 0.64 | 0.80 | 0.23 | 0.00 |

## Interpretation and limits

* The generator encodes assumptions (vocabulary, omission and error rates) chosen by the developer; a configuration tuned on it may over-fit those assumptions.
* Hard negatives (identical category, place, colour and day) are intrinsically indistinguishable without distinctive details — the proposal's stated limitation (§9.2).
* Before changing production defaults, repeat this evaluation on a dataset of independently human-written pairs (proposal §5.4), then update the configuration through the admin console.
