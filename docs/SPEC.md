# 目标
为 Emby Server 4.9.x 编写一个音乐艺术家元数据 + 图片刮削插件（中文源：网易云音乐）。
要求安装后，在 Emby 后台「媒体库 → 音乐库 → 元数据下载器/图片下载器」里能看到并勾选本插件。

# 硬性约束
- 目标框架 netstandard2.0，与 Emby 4.9.5 服务端兼容。
- 运行时只依赖 Emby 服务端提供的接口，编译用 NuGet：
  MediaBrowser.Server.Core 4.9.1.90 与 MediaBrowser.Common 4.9.1.90（若该版本拉不到，退到 4.9.1.80，并在报告中说明）。
- 插件 DLL 最终可直接放进 Emby 的 /config/plugins 目录加载（单个 DLL，不需要额外配置页/资源文件也能工作）。
- 不要引用 Emby 4.6 的旧包（参考项目用的是 4.6，仅为语义参考）。
- 代码里不要硬编码任何个人 token / cookie。

# 功能
1) MusicArtistMetadataProvider : IRemoteMetadataProvider<MusicArtist, ArtistInfo>, IHasOrder
   - Name = "音乐艺术家资料（网易云）"，Order 设为 3（排在 AudioDb/MusicBrainz 之后作为补充）。
   - GetSearchResults：GET https://music.163.com/api/search/get/web?s={Uri.EscapeDataString(name)}&type=100&offset=0&limit=10
     Header: User-Agent 浏览器 UA, Referer https://music.163.com/。解析 result.artists[]（id/name/picUrl/alias/albumSize/musicSize），
     映射为 RemoteSearchResult{ Name, ImageUrl = picUrl, ProviderIds = {"NeteaseArtist": id} }。
   - GetMetadata：
     * 若 info 里已有 ProviderIds["NeteaseArtist"] 用它；否则按名字搜索并打分选最佳：
       完全同名 100；别名（alias）命中 90；包含关系 70；其余按 albumSize/musicSize 降序兜底。
     * GET https://music.163.com/api/v1/artist/{id}?ext=true 取 artist.briefDesc（简介，可能为空）与 picUrl。
     * 返回 MetadataResult<MusicArtist>{ HasMetadata = true, Item = new MusicArtist{ Name = 网易云 artist.name? 不要改名，保持库内名; Overview = briefDesc } }，
       ProviderIds 写入 NeteaseArtist。简介为空时 Overview 不写，HasMetadata 仍 true（避免反复刷新）。
   - 必须 Catch 所有网络/JSON 异常并 _logger.Error 记录，返回空结果，绝不抛到 Emby。
   - 请求超时 10 秒。
2) MusicArtistImageProvider : IRemoteImageProvider, IHasOrder
   - Name 同上，Order = 3，Supports(item) => item is MusicArtist
   - GetSupportedImages => { ImageType.Primary }
   - GetImages：优先用 ProviderIds["NeteaseArtist"]，否则按 item.Name 搜索；返回 1 张 RemoteImageInfo{ Url = picUrl（大图，非 img1v1Url）, Type = Primary, ProviderName = Name, Language = "zh" }。
     若 picUrl 为空返回空列表。
   - GetImageResponse：用注入的 IHttpClient 直接下载返回（加 UA/Referer）。
3) Plugin : BasePlugin
   - 固定 Guid Id（自己生成一个），Name = "音乐艺术家资料（网易云）"，Description 说明来源与用途。
4) 日志：每次搜索/取详情打 _logger.Info，方便服务端日志排错。前缀统一 "[NeteaseArtist]"。

# 交付物
- 可编译的 C# 项目（src/ 下），`dotnet build -c Release` 零错误零警告。
- 构建产物 DLL 路径报告出来。
- README.md：安装步骤（拷贝 DLL 到 /config/plugins、重启 Emby、在音乐库勾选下载器）、工作原理、已知限制（仅艺术家层、简介随网易云、无配置页）。

# 构建方式（本机没有 dotnet SDK，用容器）
docker run --rm -v /home/lyzd/storage/emby-music-artist-zh:/src -w /src/src mcr.microsoft.com/dotnet/sdk:8.0 dotnet build -c Release
（镜像已存在，勿重新拉；NuGet 需要联网；若 workspace 的 obj/bin 有 root 属主问题，用 -u $(id -u):$(id -g) 重试）

# 参考资料（只读，不要修改）
/home/lyzd/storage/emby-music-artist-zh/ref/MusicChinaProvider  —— 2019 年的网易云插件源码，接口用法参考，注意它用 4.6 包与缓存文件 hack，你不要照抄那些缺点。
