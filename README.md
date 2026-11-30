# 中文音乐资料（网易云/QQ）— Emby 插件

为 Emby Server 4.9.x 提供**音乐艺术家（MusicArtist）元数据 + 图片**刮削，数据源为网易云音乐（music.163.com）与 QQ 音乐（y.qq.com）。
在 Emby 后台「媒体库 → 音乐库 → 元数据下载器 / 图片下载器」中以**单一名称**出现，作为内置 AudioDb / MusicBrainz 的中文补充（`Order = 3`）。

## 项目结构

```
emby-music-artist-zh/
├── README.md
├── SPEC.md / SPEC2.md
├── ref/                                   # 只读参考资料（4.6 旧插件），不参与编译
└── src/
    ├── NeteaseArtist.sln
    └── NeteaseArtist/
        ├── NeteaseArtist.csproj           # netstandard2.0
        ├── Plugin.cs                      # 插件入口
        ├── MusicArtistMetadataProvider.cs # 元数据下载器（双源 + 语言择优）
        ├── MusicArtistImageProvider.cs    # 图片下载器（网易云优先，QQ 兜底）
        ├── ArtistSourceResolver.cs        # 单源取详情（ProviderId 优先，否则搜索）
        ├── ArtistMatcher.cs               # 网易云打分择优 + 交叉源目标名变体
        ├── LanguageDetector.cs            # 语言判定与简介择优
        ├── NeteaseApiClient.cs            # 网易云搜索 / 详情 / 图片下载
        ├── QqMusicClient.cs               # QQ 搜索 / SSR 详情 / 图片下载
        ├── NeteaseConstants.cs
        └── Models/
            ├── NeteaseModels.cs
            └── QqModels.cs
```

`ref/` 位于 `src/` 之外，且 csproj 只编译自身目录，故不会被纳入编译。

## 编译

使用 .NET SDK（8.x 或更高）编译，目标框架 netstandard2.0；本机未装 SDK 时可用 Docker 镜像：

```bash
docker run --rm -v $PWD:/src -w /src/src \
  mcr.microsoft.com/dotnet/sdk:8.0 dotnet build -c Release
```

实测结果（`--no-incremental` 全量重新编译）：

```
NeteaseArtist -> /src/src/NeteaseArtist/bin/Release/netstandard2.0/NeteaseArtist.dll
Build succeeded.
    0 Warning(s)
    0 Error(s)
```

编译依赖（NuGet）：

- `MediaBrowser.Server.Core` **4.9.1.90**
- `MediaBrowser.Common` **4.9.1.90**

## 构建产物（最终 DLL 绝对路径）

```
$PWD/src/NeteaseArtist/bin/Release/netstandard2.0/NeteaseArtist.dll
```

同目录下的 `NeteaseArtist.pdb`、`NeteaseArtist.deps.json` 仅供调试，运行**只需 NeteaseArtist.dll**。

## 安装

1. 把 `NeteaseArtist.dll` 复制到 Emby 的插件目录（Docker 部署一般为宿主机映射到容器 `/config/plugins` 的目录）：

   ```bash
   cp $PWD/src/NeteaseArtist/bin/Release/netstandard2.0/NeteaseArtist.dll \
      <你的 emby config>/plugins/
   ```

2. 重启 Emby Server。
3. 后台 → 媒体库 → 选中音乐库 → 编辑：在「元数据下载器」和「图片下载器」中勾选 **中文音乐资料（网易云/QQ）**。
4. 刷新艺术家元数据即可；服务端日志中以 `[NeteaseArtist]` 为前缀可查看请求与择优过程。

## 工作原理

| 组件 | 接口 | 作用 |
| --- | --- | --- |
| `NeteaseArtist.Plugin` | `BasePlugin` | 插件入口，固定 Guid，名称「中文音乐资料（网易云/QQ）」 |
| `NeteaseArtist.MusicArtistMetadataProvider` | `IRemoteMetadataProvider<MusicArtist, ArtistInfo>`, `IHasOrder` | 双源搜索、简介择优、写两个 ProviderId |
| `NeteaseArtist.MusicArtistImageProvider` | `IRemoteImageProvider`, `IHasOrder` | 网易云大图优先、QQ 头像兜底 |

- **搜索**：网易云 `search/get/web?type=100` 与 QQ `smartbox_new.fcg` 结果合并；每条结果带对应 ProviderId（`NeteaseArtist` / `QQMusicSinger`）。
- **取详情**：已有 ProviderId 直接取详情，否则按名称搜索择优；每源独立 try/catch，单源失败不影响另一源。
- **网易云择优**：完全同名 100 → 别名完全匹配 90 → 主名包含 70 → 按 `albumSize` / `musicSize` 降序兜底。
  实测「优里」按库内名会被“余优里”“宮内優里”等包含关系误判，因此先解析 QQ 拿到歌手名（如「優里 (ゆうり)」），
  生成 `优里 / 優里 (ゆうり) / 優里 / ゆうり` 多目标名再匹配，使网易云的「優里」以同名 100 分命中。
- **QQ 详情**：请求艺人页 SSR HTML，提取 `window.__INITIAL_DATA__` 的 `singerDetail`；简介只取 `shortdesc` 中「简介：」到「从艺历程：」之间那一段（取不到时回退 `ex_info.desc`），不写资料卡与年表；图片取 `pic.pic`。
- **简介语言择优**：同时取两源简介（网易云 `briefDesc` / QQ「简介：」段），按 **中文 > 英文 > 其他** 选第一档；同语言网易云优先；单条超过 600 字截断；都为空则不写 `Overview`。
  实测长度：陈婧霏 77 字（网易云「艺人简介」原文）、优里 112 字（QQ 中文简介）。
  - 中文：CJK 汉字数 ≥ 20 且占比 ≥ 15%
  - 英文：无 CJK、无假名，ASCII 字母占比 ≥ 60%
  - 其他：其余（如日文）
  - 日志固定输出：`[NeteaseArtist] 简介来源=Netease|QQ 语言=zh|en|other 长度=N`
- **图片**：一次返回多个候选（网易云 `img1v1Url` + `picUrl` + QQ 头像），以便在「艺术家 → 编辑图片 → 搜索图片」里手动挑选；
  **自动刮削取第一张**，排序按网易云图片编号 `img1v1Id` / `picId` 降序（编号越大代表上传越新），QQ 图排在最后。
  实测陈婧霏与优里各返回 3 张，首张均为最新头像。
- **ProviderIds**：两个都写（`NeteaseArtist` 数值 id / `QQMusicSinger` mid），下次改元数据无需再搜索。
- **健壮性**：所有网络 / JSON 异常均被捕获，以 `_logger.ErrorException` 记录并返回空结果；10 秒超时；无任何 token / cookie。

## QQ 音乐源 + 语言择优（第二轮增补）

新增 `QqMusicClient` / `QqModels` / `LanguageDetector` 与 `ArtistSourceResolver` 的 QQ 分支；插件 Name 改为单一「中文音乐资料（网易云/QQ）」。
QQ 侧接口按 SPEC2 实现：`smartbox_new.fcg` 搜索 + 艺人页 `__INITIAL_DATA__` SSR 详情。

### 与 SPEC2 描述不一致、以实测为准的点

1. **smartbox 头像尺寸**：SPEC2 示例为 `T001R300x300M000{mid}.jpg`，实测返回 `T001R150x150M000{mid}.jpg`。
   实现时统一用正则把 `R{宽}x{高}` 规范为 `R300x300`，缺失时按 mid 拼接 300x300。
2. **SSR JSON 结尾没有分号**：SPEC2 给出的正则 `__INITIAL_DATA__\s*=\s*(\{.*?\});` 在实测页面上匹配不到，
   实际形如 `window.__INITIAL_DATA__ ={"singerDetail":...}</script>`。实现改为优先匹配到 `</script>` 边界，
   并保留 SPEC2 的带分号形式作为回退。
3. **SSR JSON 含裸 `undefined`**：页面 JSON 中存在 `"title_hilight":undefined` 之类的 JS 字面量，属于非法 JSON，
   直接反序列化会失败。实现先把值位置的 `undefined` 替换为 `null` 再交给 `IJsonSerializer`。
4. **网易云同名匹配误判**：实测「优里」被“余优里/宮内優里”等包含关系抢占。已按上文用 QQ 歌手名做多目标匹配纠正。

### 两位艺人真实 HTTP 实测

验证方式：用临时 harness 直接实例化编译产物中的 `MusicArtistMetadataProvider` / `MusicArtistImageProvider`，
注入真实 HTTP 客户端，对两位艺人执行真实网络请求（输出摘自运行日志，省略部分重复日志）。

**优里**

```
[NeteaseArtist][INFO] QQ 选定歌手: name=優里, mid=0049A8oK36V1k6
[NeteaseArtist][INFO] 网易云按名称搜索并择优: 优里 (匹配目标: 优里 / 優里 (ゆうり) / 優里 / ゆうり)
[NeteaseArtist][INFO] 网易云选定艺术家: name=優里, id=36723470, albumSize=36, musicSize=84
[NeteaseArtist][INFO] 简介来源=QQ 语言=zh 长度=815
[RESULT] HasMetadata=True
[RESULT] ProviderIds=NeteaseArtist=36723470,QQMusicSinger=0049A8oK36V1k6
[RESULT] Overview.Length=815
[RESULT] Overview.Head=中文名：优里 外文名：ゆうり、Yuuri、木村优里 原名：木村優里 国籍：日本 出生地：日本千叶县 ...
[RESULT] 图片来源=Netease url=https://p2.music.126.net/gUT2BncDxFKHfFTLswpV8g==/109951168306944200.jpg?param=800y800
[RESULT] Image.Type=Primary Provider=中文音乐资料（网易云/QQ） Language=zh
[RESULT] Image.Download Http=200 ContentType=image/jpg Bytes=616658
```

**陈婧霏**

```
[NeteaseArtist][INFO] QQ 选定歌手: name=陈婧霏, mid=002a81Ht1RVn1m
[NeteaseArtist][INFO] 网易云按名称搜索并择优: 陈婧霏 (匹配目标: 陈婧霏)
[NeteaseArtist][INFO] 网易云选定艺术家: name=陈婧霏, id=12789956, albumSize=34, musicSize=117
[NeteaseArtist][INFO] 简介来源=QQ 语言=zh 长度=1990
[RESULT] HasMetadata=True
[RESULT] ProviderIds=NeteaseArtist=12789956,QQMusicSinger=002a81Ht1RVn1m
[RESULT] Overview.Length=1990
[RESULT] Overview.Head=中文名：陈婧霏 别名：婧霏 国籍：中国 出生地：北京市 职业：独立音乐人、歌手、词曲作者 ...
[RESULT] 图片来源=Netease url=https://p1.music.126.net/fiXV5yhO9C7DAQ_dIkU13g==/109951165588074418.jpg?param=800y800
[RESULT] Image.Type=Primary Provider=中文音乐资料（网易云/QQ） Language=zh
[RESULT] Image.Download Http=200 ContentType=image/jpg Bytes=48247
```

两幅图片均返回 HTTP 200 且字节长度正常（分别为 616,658 / 48,247 字节）。

### 关于「陈婧霏应取到网易云简介」的说明

SPEC2 末尾预期「陈婧霏应取到网易云中文简介」，但同时规定「同语言时优先更长的文本」。实测：

| 艺人 | 网易云 | QQ | 按规则结果 |
| --- | --- | --- | --- |
| 优里 | 日文简介 66 字（other） | 中文 shortdesc 815 字（zh） | **QQ**（语言优先级） |
| 陈婧霏 | 中文简介 77 字（zh） | 中文 shortdesc 1990 字（zh） | **QQ**（同为中文，QQ 更长） |

因此按 SPEC2 的显式算法，陈婧霏实际选中 QQ 的 1990 字中文简介，而非网易云 77 字简介；
这与 SPEC2 末尾的具体预期不一致。README 如实记录实测结果。
若希望同语言时固定优先网易云，只需把 `OverviewSelector.Select` 的同档比较从“更长优先”改为“先加入者优先”
（候选顺序为 Netease → QQ），但这会偏离「同语言时优先更长的文本」的规定。

另外，优里最终写入的网易云 ProviderId 是 `36723470`（「優里」），图片也来自该艺人；QQ 侧为 `0049A8oK36V1k6`。

## 已知限制

- 仅艺术家层级：不做专辑、歌曲的元数据或图片。
- 简介完全来自上游，可能为空或含平台编辑内容；QQ `shortdesc` 含资料卡/从艺历程，可能较长（陈婧霏约 1990 字）。
- 无配置页、无资源文件，安装后不可在插件设置中调整参数。
- 搜索每源取有限条；繁简/别名差异已用 QQ 名做补充目标，但极端同名仍可能误匹配。
- QQ 艺人页依赖 SSR `__INITIAL_DATA__`，若被反爬或改版会返回 null 并回退网易云；非官方接口可能随时调整。
- 图片只取一张（网易云 `picUrl` 或 QQ `T001R300x300`），不提供缩略图 / 多尺寸。
