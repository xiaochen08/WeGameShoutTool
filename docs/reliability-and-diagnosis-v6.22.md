# V6.22 第二轮专项验收记录（2026-09-29）

## 结论先行

- 当前源码可以重新构建，测试构建版本为 `6.22.0.0`，不是发布包。
- 最终生成的页面 JavaScript 已在受控 Node.js 环境实际执行，不是只检查字符串；`ReliabilityTests` 100/100 通过。
- `SourcePatchTests` 210/210 通过，V6.16/V6.17 源码夹具升级和幂等断言均通过。
- 等长压缩的人工构造样本 2/2 通过。本轮还修复了一个填充序列在目标附近差 1 字节的问题，并补了旧 `CACHEPAD` 计量回归。
- 两份真实缓存副本都安全停止：原缓存 17,246 B，而当前补丁最小候选 17,446 B，空间不足 200 B；没有写入真实缓存，副本和源文件均保持不变。真实缓存等长适配仍未通过，不能宣称 WeGame 已兼容。
- `CacheCompatibilityTests` 对两份真实副本均返回 `BLOCKED`（退出码 2），这是安全拒绝，不是误报成功。
- 未启动或关闭真实 WeGame/游戏，未验证页面实机连接、WeGame 保存回执和游戏内效果；这些项目待用户单独授权。

## 本轮修复

1. `src/Patcher.cs` 的 `BuildExactLengthGzip` 继续保留“基线压缩 → 精确长度填充 → 解压完整性验证”的安全流程，并在固定主序列未命中时尝试一个有限的备用确定性序列。它只扩大候选搜索，不绕过等长要求、页面特征校验或回滚逻辑。
2. `tests/SecondRoundCacheTests.cs` 的未填充长度统计统一剥除历史尾随 `CACHEPAD`，并新增回归断言；真实样本容量不足归类为 `BLOCKED_CAPACITY`，不再把安全阻止伪装为测试异常。
3. 第一轮已加入的写入后页面只读复检保留：只有兼容性、候选文件和补丁证据完整时才更新页面基线，工具自己的页面摘要变化不会在下一次检查中误报为外部更新。

## 等长压缩验收

压缩长度均为 gzip 缓存文件字节数；资源 ID 是解压页面源码 SHA-256 的 URL-safe 无填充摘要。候选解压后检查了完整同步脚本、`Gt.decode`、结果回执关联字段、重复应用幂等和测试前后原始副本不变。

| 样本 | 页面资源 ID | 原始缓存 | 未填充候选 | 等长候选 | 结果 |
| --- | --- | ---: | ---: | ---: | --- |
| 人工构造 1 | `r8D1EakcXI6_eC2L0ukPdu2bYAG9RXsiFbDeHbhfRfE` | 29,529 B | 29,039 B | 29,529 B | 通过；备用填充序列命中 |
| 人工构造 2 | `FrHL-PRGPF05f2Mwr-pKe0OfcnOFTWBJhnMYbauTv4I` | 40,883 B | 40,203 B | 40,883 B | 通过 |
| 真实缓存副本 `f_000091` | `XNOsIMutpKMEA2-BsMgBE6xtqqxe-ZOD1z9JHbvc0P4` | 17,246 B | 17,446 B | 不可用 | 阻止；补丁比目标大 200 B |
| 真实缓存副本 `f_000091.before-wegame-shout-tool-20260919-193528.bak` | `Gxq12Vu92MsV9fRRS04pc9LIUlhCjT_XzQ8vdwmnZNo` | 17,246 B | 17,446 B | 不可用 | 阻止；补丁比目标大 200 B |

真实副本只读证据：

- `f_000091` SHA-256：`3B1F12AB790D93FA39F7A6EC28E523725D66F294F5DE81F231FCA15460CFA9B1`
- `f_000091.before-wegame-shout-tool-20260919-193528.bak` SHA-256：`0A3EC0CD99DA2C896FFBBCA08F6009B6A7D948FCB39B15A381923FDF23586885`
- 两个文件在测试前后长度、时间和 SHA-256 均未变化。

“未填充候选”只用于测量新版补丁的最低压缩体积；它不代表可以写入缓存。空间不足时工具必须停止，不能删除完整性检查或硬截断脚本。

## 最终页面脚本实际执行

`tests/ReliabilityTests.cs` 先调用当前 `Patcher.PatchSourceForTesting` 生成最终页面源码，再将其中的实际挂载脚本交给 `tests/FinalPatchScriptTests.js` 和 Node.js `vm` 环境执行。测试环境模拟了登录初始化、查询、解码、读取、保存、回读、本机回执接口、延迟响应和可控时钟，没有另写一份等价页面脚本。

覆盖结果：

- 内容一致：保存调用 0 次，发送关联的 no-save 回执。
- 内容改变：只保存 1 次，随后回读并逐条核对。
- 保存成功但回读不同：报告 `readback` / `-3`，不显示已核对。
- 登录、查询、读取、解码、保存、回读分别报告各自阶段。
- 15 秒阶段超时进入结果未知；迟到结果仍关联原操作，不放行重叠写入。
- HTTP 423 只保持暂停，不认证、不保存、不进入失败重试。
- 页面关闭、重连、重复打开和 409 写入栅栏均按单一有效页面处理。
- `node --check tests\FinalPatchScriptTests.js` 通过，Node.js 版本为 `v24.13.1`。

## 旧请求、方案切换和页面接管

`ReliabilityTests` 还验证了以下时序：方案 A 在途时确认方案 B，A 的迟到成功/失败不会把 B 标记为已核对；页面 1 心跳过期后，页面 2 不能在旧写入结果未知时重叠写入；暂停自动恢复后，A 的迟到结果只释放对应写入栅栏并保留暂停；服务器重启会清除旧页面心跳。无法确认终止的请求保持未知状态，不能只清 busy 标记重新发写入。

## 更新、暂停、退出和诊断

模拟测试验证了：工具自身写入后的已核对页面证据才可成为新基线；后续外部页面摘要变化仍可检测；页面资源、补丁或进程状态未知时不猜测、不写缓存；更新后保留受保护方案；游戏更新只触发重新核对，不自动重复安装相同补丁；重试成功后当前导出报告不会被历史失败覆盖；端口占用、请求异常和管理员重开路径保留明确状态。真实进程关闭、缓存写入和游戏效果仍未验证。

## 测试与构建复现

在 PowerShell 7、仓库根目录 `L:\WeGameShoutTool` 执行。以下命令只写入 `%TEMP%` 隔离构建目录和测试临时目录：

```powershell
$csc = 'C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\Roslyn\csc.exe'
$sevenZip = (Resolve-Path -LiteralPath 'dist\runtime\7z.exe').Path
$build = Join-Path $env:TEMP ('WeGameShoutTool-round2-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $build | Out-Null
$src = @(Get-ChildItem -LiteralPath 'src' -Filter '*.cs' -File | Sort-Object Name | ForEach-Object FullName)
$ref = @('/reference:System.Drawing.dll','/reference:System.Windows.Forms.dll','/reference:System.Web.Extensions.dll','/reference:System.IO.Compression.dll','/reference:System.IO.Compression.FileSystem.dll')
& $csc /nologo /target:winexe (('/out:' + (Join-Path $build 'WeGameShoutTool-current-source.exe'))) @ref @src
& $csc /nologo /target:exe (('/out:' + (Join-Path $build 'SourcePatchTests.exe'))) @ref 'tests\SourcePatchTests.cs'
& $csc /nologo /target:exe /main:ReliabilityTests (('/out:' + (Join-Path $build 'ReliabilityTests.exe'))) @ref @src 'tests\ReliabilityTests.cs'
& $csc /nologo /target:exe (('/out:' + (Join-Path $build 'SecondRoundCacheTests.exe'))) ('/reference:' + (Join-Path $build 'WeGameShoutTool-current-source.exe')) /reference:System.IO.Compression.dll 'tests\SecondRoundCacheTests.cs'
& $csc /nologo /target:exe (('/out:' + (Join-Path $build 'CacheCompatibilityTests.exe'))) /reference:System.IO.Compression.dll 'tests\CacheCompatibilityTests.cs'
New-Item -ItemType Directory -Path (Join-Path $build 'data') | Out-Null
Copy-Item -LiteralPath 'tests\data\safety-rules.v1.json','tests\data\templates.v5.json' -Destination (Join-Path $build 'data')
& (Join-Path $build 'SourcePatchTests.exe') (Join-Path $build 'WeGameShoutTool-current-source.exe')
& (Join-Path $build 'ReliabilityTests.exe')
& (Join-Path $build 'SecondRoundCacheTests.exe') $sevenZip 'C:\Users\123\AppData\Local\Temp\WeGameShoutTool-real-cache-copies-a7b5a5af2b924f58829f4f29d013e757\f_000091' 'C:\Users\123\AppData\Local\Temp\WeGameShoutTool-real-cache-copies-a7b5a5af2b924f58829f4f29d013e757\f_000091.before-wegame-shout-tool-20260919-193528.bak'
node --check 'tests\FinalPatchScriptTests.js'
```

本轮使用 Roslyn 直接编译当前 `src\*.cs`，再编译 `SourcePatchTests.exe`、`ReliabilityTests.exe`、`SecondRoundCacheTests.exe` 和 `CacheCompatibilityTests.exe`；运行时把 `tests\data\safety-rules.v1.json`、`tests\data\templates.v5.json` 复制到隔离构建目录的 `data` 子目录。测试入口也可直接从已有源码按上述引用复现，未使用 `dist` 中的旧程序作为当前源码构建结果。

本轮实测计数：

| 入口 | 结果 | 说明 |
| --- | --- | --- |
| `SourcePatchTests.exe` | 210 通过，0 失败，退出码 0 | 含 V6.16/V6.17 源码夹具 |
| `ReliabilityTests.exe` | 100 通过，0 失败，退出码 0 | 含最终页面脚本实际执行 |
| `SecondRoundCacheTests.exe` | 13 通过，0 失败，2 阻塞，退出码 2 | 2 个人工样本通过，2 个真实副本因空间不足安全停止 |
| `CacheCompatibilityTests.exe` | 2 个真实副本均 `BLOCKED`，退出码 2 | 原始副本保持不变 |
| `node --check tests\FinalPatchScriptTests.js` | 通过 | Node.js `v24.13.1` |

当前源码测试构建：

- 绝对路径：`C:\Users\123\AppData\Local\Temp\WeGameShoutTool-round2-final-b568426e1e8d4026906f60467bcaad52\WeGameShoutTool-current-source.exe`
- 文件版本：`6.22.0.0`
- SHA-256：`3FFA4D8513F38E04A609E95CFFC2AA22B2093C32276819884857919A000CD922`
- 该 EXE 仅用于本轮隔离测试，不是发布包，也没有替换 `dist` 或便携目录中的程序。

## V6.16/V6.17 历史夹具

当前仓库保留并使用可信的源码页面夹具，不依赖历史 EXE 运行：V6.16 夹具可识别并升级到当前关联协议；V6.17 的 legacy/current 两种挂载均可升级且再次应用幂等。夹具来自固定人工构造页面源码，不能证明历史版本曾在真实客户端运行；真实历史缓存仍待验证。

## 最小实机验收步骤（需用户单独授权）

1. 备份当前用户方案和日志；确认工具、WeGame、助手版本均显示为已支持或明确为未知。预期：未知版本只读检查，不写缓存。
2. 启动工具并打开 WeGame，进入“英雄联盟 → 辅助设置 → 其他辅助”，不要启动游戏。预期：工具显示 WeGame 运行中，页面连接状态在回应后变为已连接。
3. 在工具中编辑 10 条内容并观察草稿保存；再点击“① 保存内容并开启同步”。预期：草稿保存成功、受保护方案产生递增版本和摘要；保存失败时界面明确停在草稿阶段。
4. 确认 WeGame 已完全退出后点击“② 安装强力覆盖并重开 WeGame”。预期：缓存扫描、等长检查、写入、解压验证和重开结果分别显示；任何未知或空间不足都应停止且不改目标文件。
5. WeGame 重开后再次打开辅助设置页面，等待一次页面回应。预期：只有匹配当前会话/页面/操作/方案且回读一致，才显示“已核对”；保存回执本身不等于游戏内效果。
6. 如需验证更新路径，先让 WeGame/助手或页面资源发生真实更新，再点“③ 一键检测与修复”。预期：先核对 WeGame 内容和页面连接，补丁缺失或页面不兼容时给出对应动作，不因游戏版本变化盲目重装。
7. 最后从 WeGame 启动游戏，在训练模式或自定义房间验证效果。预期：只有实际游戏内观察或用户反馈才能记录为“游戏内效果已确认”。

任一步失败，请导出当前操作对应的诊断报告和运行日志，并保留“失败阶段、目标文件、备份位置、原始错误码、回读差异和操作编号”；不要反复强制覆盖，不要直接修改真实缓存。真实客户端操作、关闭/重开进程和缓存写入仍留待单独授权。

# 持续防覆盖与诊断说明

本轮改造把“正在编辑的草稿”“用户确认的受保护方案”和“当前页面已核对方案”分开处理。工具不会把草稿编辑误当成已应用，也不会把一次没有关联的 `code=0` 回执当成当前方案成功。

## 实际操作顺序

1. 启动工具并打开 WeGame。工具只读取版本、进程路径和本地同步服务状态。
2. 编辑、拖动、导入或随机填入内容。这些操作只更新本地草稿，并保存到文档目录的 `喊话内容.txt`。保存失败会显示为失败，不会清除原来的受保护方案。
3. 点击“① 保存内容并开启同步”。工具先校验10条内容、WeGame长度和本地安全规则，再写入 `受保护方案.json`。只有两个文件都保存成功，方案才会取得递增版本和摘要，并成为持续防覆盖的唯一来源。
4. 点击“② 安装强力覆盖并重开 WeGame”。缓存写入前会再次检查版本、页面特征和目标文件摘要；关闭 WeGame、写入缓存和重新打开属于需要用户确认的操作。
5. 打开 WeGame 的英雄联盟辅助设置页面。页面每次读取同步接口都会带上会话、页面、操作、内容版本和摘要；工具收到匹配回执并完成回读核对后，才显示“已核对”。这不等同于游戏内效果已经验证。
6. “③ 一键检测与修复”只读检查版本、当前页面缓存和补丁特征。发现补丁缺失、页面未知或版本不适用时，会先说明原因；需要写入缓存时仍要经过确认。

## 三个状态的含义

- 草稿已保存：本机编辑文件写入成功，未必已经确认为保护方案。
- 受保护方案：用户点击①后确认的10条内容。持续防覆盖只使用这一份快照，带单调递增版本和 SHA-256 摘要。
- 已核对：当前页面回应与受保护方案的会话、页面、操作、版本、摘要和错误码均匹配，并且保存后的页面读取结果一致。

“保存接口返回成功”只说明 WeGame 接口返回成功；如果回读内容不同，工具会显示“保存返回成功但回读不一致”，不会显示已核对。

## 更新、断线和手动修改

- WeGame 或助手版本变化会撤销旧的成功状态，但保留受保护方案；请点击③重新检查。
- 工具会把可可靠取得的版本、页面资源摘要和补丁状态保存到本地 `更新检测.json`，未知字段保持“未知”，不会用缓存时间猜测游戏版本。
- 页面回应超过约25秒未到达时，工具显示“连接已中断”，并撤销持续保护正常的显示。连接中断不等于缓存已被删除，需结合诊断报告继续判断。
- 页面资源或补丁特征未知时，工具暂停写入并保留适配证据，不猜测版本或路径。
- 保存请求超时或结果未知时，工具不会只清除忙碌标记再发第二次写入；当前操作会保持等待，直到页面周期安全重建或工具重启后再继续。
- 点击“暂停自动恢复”后，工具不会再发起新的恢复请求。恢复时默认继续保护原方案；工具不会把无法可靠读取的 WeGame 页面内容猜测成新方案。若要使用新内容，请在工具中编辑并重新点击①确认。

## 缓存失败与恢复

缓存写入前会记录目标文件摘要并生成备份。结果分为：写入前停止、写入成功并验证、写入失败后原缓存恢复并验证、写入和恢复都失败。报告会保留目标文件、备份位置、原始错误和恢复错误；发生失败时不会继续发起下一次重叠写入。

## 诊断报告

运行日志和诊断报告只保存在本机文档目录的 `WeGame喊话自定义工具` 下。报告包含工具/WeGame/助手版本、程序路径、页面回应、受保护方案版本与摘要、请求阶段、错误码和恢复结果，不记录完整喊话正文、密码、Cookie、Token 或验证码。导出报告前请先预览并由用户主动分享。

## 验收边界

`tests/ReliabilityTests.cs` 使用受控本地文件、模拟页面回执和延迟状态验证异步关联、保存核对、页面暂停、更新检测和失败恢复，不访问真实账号、不发送聊天、不修改真实游戏缓存。真实 Windows/WeGame 验收仍需用户单独确认后，按上面的顺序在测试账号或可回退环境进行；编译和模拟测试不能证明游戏内已经生效。
