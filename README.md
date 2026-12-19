<p align="center">
  <img src="docs/icon.png" width="64" height="64" alt="TokenSum">
</p>
<h1 align="center">TokenSum V2</h1>
<p align="center">在 Windows 上查看 Codex 的 Token 用量、五小时额度与 API 等值费用。</p>
<p align="center">
  <a href="https://github.com/zqgtba/TokenSum/releases/tag/v2.0.0"><img src="https://img.shields.io/badge/release-v2.0.0-136C69" alt="v2.0.0"></a>
  <a href="https://github.com/zqgtba/TokenSum/actions/workflows/windows.yml"><img src="https://github.com/zqgtba/TokenSum/actions/workflows/windows.yml/badge.svg" alt="Windows"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-136C69" alt="MIT"></a>
</p>
<p align="center"><b>简体中文</b> · <a href="README_EN.md">English</a></p>
<p align="center">
  <a href="https://github.com/zqgtba/TokenSum/releases/download/v2.0.0/TokenSumV2.exe">下载 EXE</a> &nbsp;·&nbsp; <a href="https://github.com/zqgtba/TokenSum/releases/download/v2.0.0/TokenSum-v2.0.0-portable.zip">便携版 ZIP</a> &nbsp;·&nbsp; <a href="https://github.com/zqgtba/TokenSum/releases/download/v2.0.0/SHA256SUMS.txt">SHA256 校验</a> &nbsp;·&nbsp; <a href="https://github.com/zqgtba/TokenSum/releases/latest">最新版本</a>
</p>

同样用掉 10% 的 Codex 额度，不同模型处理了多少 Token？其中多少来自缓存？如果换成按量计费的 API，这些请求大约值多少钱？

TokenSum 是为回答这些问题开发的个人开源工具。它读取本机 Codex 会话日志，把**实际记录的用量**和**按当前使用方式推算的结果**放在同一个窗口里。无需 API Key，无需安装，运行时不联网。

![TokenSum 用量明细，按模型和推理强度分组，展示当前五小时窗口及历史参考值](docs/dashboard.png)

*Windows 上使用[模拟数据](tests/Preview.cs)渲染的真实 WPF 界面。图中的 46% 是额度快照，4.31 美元是按该窗口用量推算的满额 API 等值。*

## 开始使用

1. 在 Windows 10 或 11 上准备好 [.NET Framework 4.8](https://dotnet.microsoft.com/en-us/download/dotnet-framework/net48) 或更新的 4.x 版本。需要本机已有的 Codex 会话日志。
2. 从[最新版本](https://github.com/zqgtba/TokenSum/releases/latest)下载 `TokenSumV2.exe`，或者解压便携版 ZIP。双击 EXE 即可运行，单文件也能使用。
3. 程序每 15 秒刷新。点击「刷新」或按 **F5** 可立即重读。没有当前窗口时，先选「用量明细 → 全部」查看历史记录。

发布的 EXE 未做数字签名。下载后可在 PowerShell 中运行以下命令，将结果与同一版本的 [SHA256SUMS.txt](https://github.com/zqgtba/TokenSum/releases/download/v2.0.0/SHA256SUMS.txt) 中对应文件名的值比较。下载 ZIP 时请把命令中的文件名换成 ZIP 文件名。

```powershell
Get-FileHash .\TokenSumV2.exe -Algorithm SHA256
```

## 从界面读懂用量

顶部始终显示当前五小时窗口。切换下方的时间范围不会改变顶部数字。浅绿色横条显示同套餐历史参考值。

| 页面 | 可以查看什么 |
| --- | --- |
| **用量明细** | 按「模型 × 推理强度」「模型」或「推理强度」分组。可选本窗口、今日、近 7 天或全部。今日和近 7 天按本机自然日统计，包含今天。 |
| **额度对比** | 按套餐分开，比较全部历史中各组每消耗 1 个百分点对应的 Token、满额 Token 和满额 API 等值。只按强度分组时会合并不同模型。 |
| **历史窗口** | 查看各窗口的重置时间、已用比例、观测增量和本机用量。悬停可看模型组成和计价覆盖。 |
| **官方单价** | 对照程序内置的短、长上下文单价。未匹配的模型也会列出，方便查找费用缺口。 |

表格里的「非缓存输入」包含缓存写入，「输出」包含推理 Token。悬停在明细行可查看普通输入、缓存写入、长请求数和模型补全次数。金额后的 `*` 表示只计了部分用量。`—` 表示缺少可用价格或有效样本。

## Token、模型和推理强度从哪里来

[日志扫描器](src/Usage.cs)按文件增量读取 JSONL，再由[统计代码](src/Analysis.cs)按时间汇总。

- **逐次用量**优先取 `token_usage_record.payload.usage`。有 `response_id` 时按该 ID 去重，包括不同文件中的重复记录。相邻的 `event_msg / token_count` 可为请求补充额度快照。
- **旧格式**使用 `token_count` 中的累计差值。首条或累计计数回退时优先采用 `last_token_usage`，缺失时采用当次累计值。总量取日志的 `total_tokens`，不会再把缓存或推理重复相加。
- **模型**优先使用逐次记录里的 `model`。缺失时，按 `turn_id` 从同轮 `turn_context` 补全。**推理强度**直接取该上下文的 `effort`，不会根据推理 Token 反推。没有轮次 ID 时使用最近上下文，仍无法识别的字段显示「未知」。

扫描器只处理换行结束、长度不超过 64 KiB 的记录，并在前 320 字节筛选事件类型。尚未写完的行会留到下次读取。过长的行、字段布局变化或缺失日志都可能让统计不完整。

## 五小时额度如何估算

程序从 `rate_limits.primary` 或 `secondary` 读取时长为 300 分钟、带重置时间的 Codex 额度记录，兼容未提供 `limit_id` 的日志。同一套餐中，重置时间与组内首条相差不超过 20 秒的记录归到同一窗口。

**先确定基线。** 首条已用比例不超过 1% 时，从 0% 开始，计入首条用量。超过 1% 时，以首条百分比为起点，只用之后的增量推算。窗口总用量仍保留首条。百分比没有增长时不外推，窗口过期后等待新记录。

| 指标 | 计算方法 |
| --- | --- |
| 观测增量 | 最新已用百分比 − 起点百分比，以百分点计 |
| 每 1% 对应用量 | 基线后纳入的 Token 或已计价美元 ÷ 观测增量 |
| 满额估算 | 每 1% 对应用量 × 100 |
| 剩余估算 | 满额估算 × (100 − 最新已用百分数) ÷ 100 |

例如，第一次看到窗口时已用 30%，后来升至 50%，这段时间新增请求的 API 等值合计 4 美元。按这 20 个百分点推算，满额约为 20 美元，剩余 50% 约为 10 美元。

- **历史参考**取同套餐最近最多 10 个已到期窗口，要求观测增量至少 20 个百分点、计价覆盖至少 90%，显示满额美元的中位数与范围。
- **分组比较**只使用同套餐、同窗口内连续同组的请求段，每段至少 3 次请求且额度增加至少 5 个百分点。切换分组后用首条读数与此前峰值中的较高值作基线，不把切换时的跳变归给新组。各段用量求和后除以累计百分点，累计值可以超过 100。未知套餐不参与比较，段数为零表示样本不足。

## API 等值如何计算

**价格快照更新于 2026-12-19**，来源为 [OpenAI API 定价](https://developers.openai.com/api/docs/pricing)的 Standard 档与[提示缓存说明](https://developers.openai.com/api/docs/guides/prompt-caching)。[内置价格表](src/Analysis.cs)按模型全名或带有效 `-YYYY-MM-DD` 后缀的模型名匹配。程序不会联网更新，历史请求也统一使用这份快照。

```text
普通输入 = 输入总量 − 缓存读取 − 缓存写入
美元等值 = (普通输入 × 输入单价 + 缓存读取 × 读取单价
         + 缓存写入 × 写入单价 + 输出 × 输出单价) ÷ 1,000,000
```

逐请求计价，汇总后再格式化金额。缓存写入按 30 分钟标准价。单次输入总量（含缓存）**超过 272,000 Token** 时，整次请求的普通输入、缓存读取和写入单价均乘 2，输出单价乘 1.5。推理强度没有额外系数。

<details>
<summary>查看 11 个模型的短上下文单价（美元 / 百万 Token）</summary>

| 模型 | 普通输入 | 缓存读取 | 缓存写入 | 输出 |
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

例如，`gpt-6.2-sol` 有 100,000 个输入 Token，其中 60,000 个来自缓存读取、10,000 个写入缓存，另有 2,000 个输出 Token。按上表折算为 `(30,000 × 2 + 60,000 × 0.1 + 10,000 × 2.5 + 2,000 × 10) ÷ 1,000,000 = 0.111 美元`。

## 如何理解误差

- **额度是整个窗口的快照。** 本机只能看到部分请求。百分比取整、并发、上报延迟、切换设备或账号都可能影响推算。同套餐且重置时间相同的账号可能被合并。分组差异也受任务类型、上下文长度和缓存比例影响，不能单独归因于推理强度。
- **费用只覆盖有效且能匹配单价的请求。** 例如 `codex-auto-review` 仍计入 Token，但没有对应美元金额。计价覆盖率等于已计价 Token 占总 Token 的比例，不能用它推断缺失费用。
- **等值费用仅供比较。** 不含工具费、加速附加费、批量折扣等。实际 API 缓存策略和账单可能不同。TokenSum 由个人独立开发，与 OpenAI 无隶属关系，不能用于认定官方额度或实际扣费。

## 本地数据与隐私

默认读取 `%USERPROFILE%\.codex`，设置了非空 `CODEX_HOME` 时以它为根目录。程序只读扫描以下两个目录和子目录中的 `*.jsonl` 文件。

```text
<CODEX_HOME>/
├── sessions/
└── archived_sessions/
```

程序不读取登录凭据，不发送日志，不写入统计数据库。扫描缓存只保存在内存中。界面底部的提示和悬停信息可能显示本机路径。分享截图或提交问题前，请遮挡路径、套餐和不希望公开的用量信息，避免上传原始日志。

## 构建与测试

使用 Windows PowerShell 5.1 和 .NET Framework 4.8 自带的 C# 编译器。关闭正在运行的本地构建，在仓库根目录执行以下命令。

```powershell
.\build.ps1                  # 生成 dist\TokenSumV2.exe
.\build.ps1 -Test            # 构建并运行测试，默认不读取个人日志
.\build.ps1 -Test -Preview   # 同时生成模拟数据界面图 dist\dashboard.png
```

[构建脚本](build.ps1)将 [XAML 界面](src/Main.xaml)和[图标](src/TokenSum.ico)嵌入 EXE。[测试](tests/Check.cs)覆盖价格边界、模型匹配、日志增量、窗口和分组计算及界面布局。[Windows 工作流](.github/workflows/windows.yml)还会启动编译出的程序并检查主窗口。

如需在本机验证真实日志，可显式运行 `.\build.ps1 -Test -UseLocalLogs`。这会在控制台打印本机模型、套餐、时间和用量汇总，请勿公开该输出。

## 许可证

[MIT](LICENSE) © 2026 zqgtba
