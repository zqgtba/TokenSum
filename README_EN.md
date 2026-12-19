<p align="center">
  <img src="docs/icon.png" width="64" height="64" alt="TokenSum">
</p>
<h1 align="center">TokenSum V2</h1>
<p align="center">Track local Codex tokens, five-hour usage limits and equivalent API costs on Windows.</p>
<p align="center">
  <a href="https://github.com/zqgtba/TokenSum/releases/tag/v2.0.0"><img src="https://img.shields.io/badge/release-v2.0.0-136C69" alt="v2.0.0"></a>
  <a href="https://github.com/zqgtba/TokenSum/actions/workflows/windows.yml"><img src="https://github.com/zqgtba/TokenSum/actions/workflows/windows.yml/badge.svg" alt="Windows"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-136C69" alt="MIT"></a>
</p>
<p align="center"><a href="README.md">简体中文</a> · <b>English</b></p>
<p align="center">
  <a href="https://github.com/zqgtba/TokenSum/releases/download/v2.0.0/TokenSumV2.exe">Download EXE</a> &nbsp;·&nbsp; <a href="https://github.com/zqgtba/TokenSum/releases/download/v2.0.0/TokenSum-v2.0.0-portable.zip">Portable ZIP</a> &nbsp;·&nbsp; <a href="https://github.com/zqgtba/TokenSum/releases/download/v2.0.0/SHA256SUMS.txt">SHA256 checksums</a> &nbsp;·&nbsp; <a href="https://github.com/zqgtba/TokenSum/releases/latest">Latest release</a>
</p>

How many tokens did each model process for the same 10% of your Codex quota? How much input came from the cache? What would those requests cost at API rates?

TokenSum is an independent desktop app built to answer these questions from local Codex session logs. It puts **recorded usage** and **estimates based on your current workload** side by side. It runs offline without installation or an API key.

![TokenSum showing usage by model and reasoning effort, the current five-hour window and recent historical estimates](docs/dashboard.png)

*The actual WPF dashboard rendered on Windows with [synthetic data](tests/Preview.cs). The 46% figure comes from a quota snapshot. The $4.31 figure projects the equivalent API cost for a full window.*

## Get started

1. Use Windows 10 or 11 with [.NET Framework 4.8](https://dotnet.microsoft.com/en-us/download/dotnet-framework/net48) or a later 4.x version. You need local Codex session logs for usage data.
2. Download `TokenSumV2.exe` from the [latest release](https://github.com/zqgtba/TokenSum/releases/latest) or extract the portable ZIP. Double-click the EXE. It runs as a single file.
3. The interface is in Simplified Chinese. It refreshes every 15 seconds. Click **刷新** (Refresh) or press **F5** to update immediately. If the current window is empty, try **用量明细 → 全部** (Usage → All).

The EXE is unsigned. Run the following PowerShell command and compare the result with the corresponding entry in [SHA256SUMS.txt](https://github.com/zqgtba/TokenSum/releases/download/v2.0.0/SHA256SUMS.txt). To verify the ZIP, substitute its filename.

```powershell
Get-FileHash .\TokenSumV2.exe -Algorithm SHA256
```

## Read the dashboard

The top panel always shows the current five-hour window, even when you change the time range below. The green strip shows historical estimates for the same plan.

| Tab | What to look for |
| --- | --- |
| **用量明细 · Usage** | Group by model and reasoning effort, model alone or effort alone. Choose 本窗口 (current window), 今日 (today), 近 7 天 (last seven days) or 全部 (all). Day ranges use local calendar dates and include today. |
| **额度对比 · Quota comparison** | Compare tokens per percentage point, projected tokens and projected API dollars per full window. The tab uses all history and separates plans. Grouping by effort alone combines models. |
| **历史窗口 · History** | Review reset times, usage percentages, observed changes and local token counts. Hover over a row to see the model mix and pricing coverage. |
| **官方单价 · Prices** | Inspect the built-in short and long context rates. Models without a price match are also listed. |

The non-cached input column includes cache writes. Output includes reasoning tokens. Hover over a usage row for regular input, cache writes, long requests and counts of models inferred from context. An asterisk (`*`) marks partial prices. A dash (`—`) indicates missing prices or insufficient data.

## How tokens, models and reasoning effort are identified

The [scanner](src/Usage.cs) reads JSONL files incrementally. The [analysis code](src/Analysis.cs) combines the records in time order.

- **Per-request usage** comes from `token_usage_record.payload.usage` when available. Nonempty `response_id` values are deduplicated across files. A nearby `event_msg / token_count` event can supply the quota snapshot.
- **Older logs** use changes in cumulative `token_count` totals. For the first reading or after a counter reset, the scanner prefers `last_token_usage` and falls back to the current total. It uses the reported `total_tokens` without adding cached or reasoning tokens again.
- **Model** comes first from the per-request `model` field. If missing, the scanner looks up `turn_context` by `turn_id`. **Reasoning effort** comes directly from that context's `effort` field. The scanner never infers effort from the number of reasoning tokens. Records without a turn ID use the latest context. Unresolved fields appear as 未知 (unknown).

The scanner processes newline-terminated records up to 64 KiB long and checks the first 320 bytes for relevant event types. It revisits incomplete lines on the next scan. Long lines, format changes or missing logs can leave gaps.

## Estimating a five-hour window

TokenSum looks in `rate_limits.primary` and `secondary` for a 300-minute Codex limit with a reset time. It accepts missing `limit_id` values for compatibility. Within each plan, reset times up to 20 seconds from the first reset time in a group belong to the same window.

**Set the baseline first.** If the first reading is at or below 1%, the baseline is zero and the first request counts. Otherwise the first percentage becomes the baseline. Only subsequent usage contributes to the projection, while the window total still includes the first request. There is no projection without a positive change. An expired window needs a new quota event before the top panel updates.

| Metric | Calculation |
| --- | --- |
| Observed change | Latest percentage used − baseline, in percentage points |
| Usage per point | Eligible tokens or priced dollars divided by observed change |
| Full window | Usage per point × 100 |
| Remaining | Full window × (100 − latest percentage used) ÷ 100 |

For example, if the first reading is 30% and the latest is 50%, with $4 of priced requests in between, the observed change is 20 points. The full-window estimate is $20. At 50% remaining, that leaves about $10 of equivalent usage.

- **Historical reference** shows the median and range of projected dollars for up to ten recent expired windows on the same plan. Each needs at least 20 observed percentage points and 90% pricing coverage.
- **Group comparisons** use consecutive runs within one plan and window, with at least three requests and a rise of at least five points. After a group switch, the higher of the new group's first reading and the previous peak forms the baseline. This excludes the jump at the switch. TokenSum divides pooled usage by pooled points, which can exceed 100 across windows. Unknown plans are excluded. Zero qualifying runs means insufficient evidence.

## Estimating API costs

**Price snapshot updated December 19, 2026.** The [built-in table](src/Analysis.cs) uses [OpenAI Standard API rates](https://developers.openai.com/api/docs/pricing) and [prompt caching rules](https://developers.openai.com/api/docs/guides/prompt-caching). It accepts exact model names and valid `-YYYY-MM-DD` suffixes. All historical requests use the same offline snapshot. There are no automatic price updates.

```text
regular input = total input − cache reads − cache writes
estimated USD = (regular input × input rate + cache reads × read rate
              + cache writes × write rate + output × output rate) ÷ 1,000,000
```

TokenSum prices each request and rounds only for display after summing. Writes use the 30-minute rate. When a request has **more than 272,000 input tokens** including cached tokens, all input, read and write rates double for that request and the output rate is multiplied by 1.5. Reasoning effort has no separate multiplier.

<details>
<summary>Short context rates for all 11 models (USD per million tokens)</summary>

| Model | Regular input | Cache read | Cache write | Output |
| --- | ---: | ---: | ---: | ---: |
| gpt-6.3-astra | 8 | 0.40 | 10 | 40 |
| gpt-6.2-astra | 8 | 0.40 | 10 | 40 |
| gpt-6.2-sol | 2 | 0.10 | 2.50 | 10 |
| gpt-6.1-sol | 2 | 0.10 | 2.50 | 10 |
| gpt-6.1-terra | 1 | 0.05 | 1.25 | 5 |
| gpt-6-luna | 0.10 | 0.01 | 0.125 | 0.50 |
| gpt-6-astra | 10 | 1 | 12.50 | 50 |
| gpt-6-sol | 2 | 0.20 | 2.50 | 10 |
| gpt-5.6-sol | 5 | 0.50 | 6.25 | 30 |
| gpt-5.6-terra | 2 | 0.20 | 2.50 | 12 |
| gpt-5.6-luna | 0.20 | 0.02 | 0.25 | 1.20 |

</details>

For example, a `gpt-6.2-sol` request has 100,000 input tokens including 60,000 cache reads and 10,000 cache writes, plus 2,000 output tokens. The estimate is `(30,000 × 2 + 60,000 × 0.1 + 10,000 × 2.5 + 2,000 × 10) ÷ 1,000,000 = USD 0.111`.

## Limitations

- **Quota readings cover the whole window.** Local logs may capture only part of the activity. Rounding, concurrent requests, delayed updates, other devices and account changes affect projections. Accounts with matching plans and reset times may be combined. Workload, context length and cache use also affect comparisons, so a difference cannot be attributed to effort alone.
- **Pricing covers only valid requests with a price match.** Unpriced models such as `codex-auto-review` still count toward token totals. Coverage is the percentage of tokens with prices. It does not measure the share of costs captured.
- **Dollar amounts are estimates.** Tool fees, speed premiums, batch discounts and other charges are excluded. Actual API caching and billing can differ. This independent project is unaffiliated with OpenAI. Use official account and billing information for definitive limits and charges.

## Local data and privacy

TokenSum uses `%USERPROFILE%\.codex` by default. A nonblank `CODEX_HOME` overrides that root. The app opens local `*.jsonl` files read-only and scans these directories recursively.

```text
<CODEX_HOME>/
├── sessions/
└── archived_sessions/
```

It does not read sign-in credentials, send logs or write a usage database. Scan results are cached in memory. The status line and tooltips may show local paths. Before sharing screenshots, hide any paths, plan details and usage you want to keep private. Avoid posting raw logs.

## Build and test

Use Windows PowerShell 5.1 and the C# compiler included with .NET Framework 4.8. Close any running copy of your build and run these commands from the repository root.

```powershell
.\build.ps1                  # Build dist\TokenSumV2.exe
.\build.ps1 -Test            # Build and run tests without reading personal logs
.\build.ps1 -Test -Preview   # Also render dist\dashboard.png with synthetic data
```

The [build script](build.ps1) embeds the [XAML view](src/Main.xaml) and [icon](src/TokenSum.ico) in the EXE. [Tests](tests/Check.cs) cover pricing thresholds, model matching, incremental scans, quota windows, grouping and UI layout. The [Windows workflow](.github/workflows/windows.yml) also starts the compiled app and checks that the main window opens.

To test against your own logs, explicitly run `.\build.ps1 -Test -UseLocalLogs`. This prints local models, plans, times and usage summaries to the console. Keep that output private.

## License

[MIT](LICENSE) © 2026 zqgtba
