# AiDocks

Windows 屏幕边缘的 AI 监测黑舌。没有托盘，不进 Alt+Tab，闲时收成贴边的一小片；划过去展开圆环，再点开详情卡。

同一套外观，三条产品线，按需要只开一个。**点下面的链接直接开始下载**，不用去 Releases 页里翻：

| 我想要 | 点这里下载 | 大小 |
| --- | --- | --- |
| **额度 + 线路**（推荐，一个顶两个） | **[⬇️ TwinDock.exe](https://github.com/Nixz0824/AiDocks/releases/latest/download/TwinDock.exe)** | ~62 MB |
| 只看剩余额度 | [⬇️ QuotaDock.exe](https://github.com/Nixz0824/AiDocks/releases/latest/download/QuotaDock.exe) | ~62 MB |
| 只看线路稳不稳 | [⬇️ LineDock.exe](https://github.com/Nixz0824/AiDocks/releases/latest/download/LineDock.exe) | ~62 MB |

**不知道选哪个就下 TwinDock**：额度环和线路监测都在里面，一个顶两个。

- 只支持 64 位 Windows 10 / 11；单文件 exe，**双击就用，不用装 .NET**，删掉这个文件就是卸载。
- 第一次打开如果弹出「Windows 已保护你的电脑」，点 **更多信息 → 仍要运行** 就行。没买代码签名证书的单文件程序都会这样提示，不是报错。
- 想核对文件完整性：[SHA256SUMS.txt](https://github.com/Nixz0824/AiDocks/releases/latest/download/SHA256SUMS.txt)。

<p align="center">
  <img src="docs/screenshots/twin-codex.png" width="300" alt="AiDocks：贴边黑舌展开后的额度与线路详情卡" />
</p>

贴边黑舌的交互灵感来自 Vinz（[@hivinz_](https://x.com/hivinz_)）的 macOS 应用 [Codenotch](https://github.com/vinzdg/codenotch)。他当时只做了 Mac，这里是 Windows 上的独立重写，不是官方移植，也没有用他的源码或品牌。详见 [ATTRIBUTION.md](ATTRIBUTION.md)。

---

## AI 额度 + AI 网络 · TwinDock

一张卡里同时看剩余额度和当前线路。适合一直开着写代码、要顺手确认「还能用、路通不通」。

<p>
<img src="docs/screenshots/twin-codex.png" alt="TwinDock：Codex 额度与线路详情" width="270" />
<img src="docs/screenshots/twin-grok.png" alt="TwinDock：Grok 额度与线路详情" width="270" />
<img src="docs/screenshots/twin-picker.png" alt="TwinDock：加号菜单" width="270" />
</p>

详情卡上半是额度窗口（5 小时 / 周 / 月），下半是延迟折线、丢包、抖动、官方状态灯，以及国内对照和出口节点。顶部 `+` 勾选要盯的服务商、开机启动、检查更新。

---

## AI 额度 · QuotaDock

只监测订阅额度。登录过本机 CLI / 桌面端之后会自动读，不要求再输密码。

<p>
<img src="docs/screenshots/quota-codex.png" alt="QuotaDock：Codex 额度详情" width="270" />
<img src="docs/screenshots/quota-grok.png" alt="QuotaDock：Grok 额度详情" width="270" />
<img src="docs/screenshots/quota-picker.png" alt="QuotaDock：加号菜单" width="270" />
</p>

目前可读：

- **Codex**：本机 Codex / ChatGPT 登录（同一套额度，加号里只显示 Codex）
- **Grok Build**：点击加号里的 Grok Build 展开次级菜单，可独立勾选 **桌面端**（原 Cursor）与 **CLI 终端**（`grok login`）
- **Claude**：Claude Code / Claude Desktop
- **Gemini**：点击加号里的 Gemini 展开次级菜单，可独立勾选 **Antigravity**（反重力）、**Gemini CLI**（按 Pro / Flash 模型分组显示限额）与 **AI Studio**
- **OpenCode Go**：`opencode auth login` 或本机 API Key
- **Kimi / WorkBuddy / GLM / Qoder / Trae / MiniMax**：每个品牌在加号里只有一项；国内版与国际版是同一条接口的不同 host，程序按顺序自动探测，不用自己选区域。只读本机已登录的桌面端 / CLI 或 API Key。

没登录时圆环显示 `—`，不会向模型服务发生成请求，也不消耗额度。

国内订阅额度都只读本机已有的登录或 Key，不代登录、不存密码：

| 服务商 | 本机需要 | 额度接口 | 重置时间来自 |
| --- | --- | --- | --- |
| Kimi | Kimi Code CLI（`kimi login`）或 `KIMI_API_KEY` | `/coding/v1/usages` | `usage.resetTime`（周）、`limits[].detail.resetTime`（5 小时）；总额度行本身无重置字段 |
| WorkBuddy | WorkBuddy / CodeBuddy 桌面端已登录 | 计费 meter 接口（汇总 + 资源两条） | 资源接口 `CycleEndTime` |
| GLM | GLM Coding Plan 的 API Key（`BIGMODEL_API_KEY` / `ZAI_API_KEY`） | `/api/monitor/usage/quota/limit` | `limits[].nextResetTime` |
| Qoder | Qoder 桌面端已登录，或 `QODER_PAT` | `/api/v2/quota/usage` | `expiresAt`（套餐到期时间；Qoder 没有滚动窗口） |
| Trae | Trae 桌面端已登录，或 `TRAE_TOKEN` | `/trae/api/v2/pay/ide_user_ent_usage` | `entitlement_base_info.end_time` |
| MiniMax | `MINIMAX_API_KEY`（M Plan / 旧版 Token Plan） | `/v1/token_plan/remains` | `end_time`（5 小时）、`weekly_end_time`（周） |

超过 24 小时的重置时间显示成「周几 时:分」，超过一周的显示成「月-日 时:分」；接口本身不给重置时间的行显示「重置时间未知」。

国内域名直连、国际域名走本机代理：同一品牌的国内版与国际版是同一条接口的不同 host，程序按顺序探测，加号里只占一项。

---

## AI 网络 · LineDock

盯的是「走当前代理，连国外各大 AI 稳不稳」，不是泛泛的网速测试。延迟颜色：绿快、黄一般、橙偏慢、红很慢。

<p>
<img src="docs/screenshots/line-grok.png" alt="LineDock：Grok 线路详情" width="270" />
<img src="docs/screenshots/line-codex.png" alt="LineDock：Codex 线路详情" width="270" />
<img src="docs/screenshots/line-picker.png" alt="LineDock：加号菜单" width="270" />
</p>

会探测 Grok、Codex、Claude、Gemini、Cursor；识别本机已生效的代理（Clash / tntcloud / 云云等，未知客户端也会扫本地端口）。详情卡给出延迟、丢包、抖动、官方状态，以及国内对照和出口地区。

---

## 怎么用

1. 在上面那张下载表里点一个 exe（不知道选哪个就用 `TwinDock.exe`）。绿色单文件，双击就能开，不用装 .NET。
2. 贴在屏幕左或右边缘；拖黑舌可以换边、换显示器。
3. 指针靠近展开圆环；悬停或单击看详情；移开会收回。
4. 顶部 `+`：勾选服务商、开机启动、立即刷新、检查更新、问题反馈。底部 `×` 退出。
5. 第一次可能被 SmartScreen 拦截，选「仍要运行」。再开一次会关掉旧实例，只留最新这一份。

三条线可以同时开，叠在一起时把黑舌上下拖开即可。

## 代理和登录，换软件也能用

不要求特定 VPN / 加速器品牌。只要本机已经能出国，程序会按这个顺序走当前通路：

1. TUN / TAP 隧道（Clash / sing-box / LetsVPN / WARP 等开了虚拟网卡）
2. 系统代理或 PAC
3. `HTTP_PROXY` / `HTTPS_PROXY` / `ALL_PROXY`
4. 本机 HTTP / SOCKS 端口（认识 Clash、v2rayN、tntcloud、云云等；不认识的客户端只要在听端口，也会当本地代理用）

额度查询走同一条通路，所以换了加速器不会导致「圆环全是网络不可用」。没开代理、直连被墙时，线路会显示未通/阻断，额度可能暂时读不到——这是网络本身的问题，不是某个品牌没适配。

额度只读本机已经登录过的 CLI / 桌面端，不要求再输密码。换用 Codex Desktop、ChatGPT Desktop、Claude Code、Cursor Nightly、Gemini CLI 等常见安装位置都能找到登录。没登录的那一家圆环显示 `—`，不会去消耗额度。

## 自己编译

需要 [.NET 10 SDK](https://dotnet.microsoft.com/download) 和 64 位 Windows。

```powershell
dotnet publish LineDock\LineDock.csproj   -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist\LineDock
dotnet publish QuotaDock\QuotaDock.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist\QuotaDock
dotnet publish TwinDock\TwinDock.csproj   -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist\TwinDock
```

自检：

```powershell
dotnet run --project LineDock  -- --self-test
dotnet run --project QuotaDock -- --self-test
dotnet run --project TwinDock  -- --self-test
```

## 密钥

不把 Token、OAuth secret、本机 `auth.json` 提交进仓库。额度只读各官方 CLI / 桌面端已经写在本机的登录。细节见 [SECURITY.md](SECURITY.md)。

## 数据与隐私

- 额度请求只发给签发该登录的官方接口（OpenAI / Anthropic / xAI / Cursor / Google / OpenCode），不经过第三方中转。
- 线路探测走本机系统代理或发现的本地 HTTP/SOCKS，目标是各 AI 站点与公开状态源。
- 不调用模型生成接口，不上传对话，不写遥测。
- 设置在 `%APPDATA%\<程序名>\settings.json`。额度缓存不含 Token，在 `%LOCALAPPDATA%\<程序名>\`。

额度接口不是服务商对外承诺的稳定 API，对方改返回结构后，对应圆环可能暂时读不到。

## 目录

```
AiDocks/
  LineDock/     AI 网络
  QuotaDock/    AI 额度
  TwinDock/     AI 额度 + AI 网络
  latest.json   检查更新用的版本与下载地址
  docs/screenshots/
```

更细的额度 Provider 说明见 [QuotaDock/README.md](QuotaDock/README.md)。归属见 [ATTRIBUTION.md](ATTRIBUTION.md)。

## 许可

[MIT](LICENSE)
