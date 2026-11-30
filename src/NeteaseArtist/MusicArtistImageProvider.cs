using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Common.Net;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Configuration;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Logging;
using MediaBrowser.Model.Providers;
using MediaBrowser.Model.Serialization;

namespace NeteaseArtist
{
    /// <summary>
    /// 音乐艺术家图片下载器：优先网易云 picUrl 大图，缺失时回退 QQ 音乐 T001R300x300 头像。
    /// </summary>
    public class MusicArtistImageProvider : IRemoteImageProvider, IHasOrder
    {
        private readonly ILogger _logger;
        private readonly NeteaseApiClient _client;
        private readonly QqMusicClient _qqClient;
        private readonly ArtistSourceResolver _resolver;

        public MusicArtistImageProvider(ILogManager logManager, IHttpClient httpClient, IJsonSerializer jsonSerializer)
        {
            _logger = logManager.GetLogger("NeteaseArtist");
            _client = new NeteaseApiClient(httpClient, jsonSerializer, _logger);
            _qqClient = new QqMusicClient(httpClient, jsonSerializer, _logger);
            _resolver = new ArtistSourceResolver(_client, _qqClient, _logger);
        }

        public string Name => NeteaseConstants.ProviderName;

        public int Order => 3;

        public bool Supports(BaseItem item)
        {
            return item is MusicArtist;
        }

        public IEnumerable<ImageType> GetSupportedImages(BaseItem item)
        {
            return new List<ImageType> { ImageType.Primary };
        }

        public async Task<IEnumerable<RemoteImageInfo>> GetImages(BaseItem item, LibraryOptions libraryOptions, CancellationToken cancellationToken)
        {
            var name = item != null ? item.Name : null;

            try
            {
                if (!(item is MusicArtist))
                {
                    return new List<RemoteImageInfo>();
                }

                var neteaseId = GetExistingProviderId(item, NeteaseConstants.ProviderIdKey);
                var qqMid = GetExistingProviderId(item, NeteaseConstants.QqProviderIdKey);

                var qq = await _resolver.LoadQqAsync(qqMid, name, cancellationToken).ConfigureAwait(false);
                var matchTargets = NameVariantBuilder.Build(name, qq != null ? qq.Name : null);
                var netease = await _resolver.LoadNeteaseAsync(neteaseId, name, matchTargets, cancellationToken).ConfigureAwait(false);

                var images = new List<RemoteImageInfo>();
                var detail = netease != null ? netease.Detail : null;

                // 网易云同一艺人有两张图：img1v1Url（App 显示的方形头像）与 picUrl（旧横向图）。
                // picId / img1v1Id 是递增的图片编号，值越大代表上传越新。
                var candidates = new List<KeyValuePair<string, long>>();
                if (detail != null)
                {
                    if (!string.IsNullOrWhiteSpace(detail.img1v1Url))
                    {
                        candidates.Add(new KeyValuePair<string, long>(detail.img1v1Url, detail.img1v1Id));
                    }

                    if (!string.IsNullOrWhiteSpace(detail.picUrl))
                    {
                        candidates.Add(new KeyValuePair<string, long>(detail.picUrl, detail.picId));
                    }
                }
                else if (netease != null && !string.IsNullOrWhiteSpace(netease.PicUrl))
                {
                    candidates.Add(new KeyValuePair<string, long>(netease.PicUrl, 0));
                }

                // 最新在前；编号相同或缺失时保持加入顺序（img1v1 先）。Enby 自动刮削取第一张。
                foreach (var candidate in candidates.OrderByDescending(c => c.Value))
                {
                    var raw = candidate.Key;
                    var url = raw.IndexOf("img1v1", StringComparison.OrdinalIgnoreCase) >= 0
                        ? raw
                        : AppendParameter(raw, "param=800y800");

                    if (images.Any(i => string.Equals(i.Url, url, StringComparison.Ordinal)))
                    {
                        continue;
                    }

                    images.Add(new RemoteImageInfo
                    {
                        Url = url,
                        Type = ImageType.Primary,
                        ProviderName = Name,
                        Language = "zh"
                    });
                }

                // QQ 头像没有可靠的时间信息，排在网易云之后，仅在搜索结果里供手动挑选。
                if (qq != null && !string.IsNullOrWhiteSpace(qq.PicUrl))
                {
                    var qqUrl = qq.PicUrl;
                    if (!images.Any(i => string.Equals(i.Url, qqUrl, StringComparison.Ordinal)))
                    {
                        images.Add(new RemoteImageInfo
                        {
                            Url = qqUrl,
                            Type = ImageType.Primary,
                            ProviderName = Name,
                            Language = "zh"
                        });
                    }
                }

                if (images.Count == 0)
                {
                    _logger.Info("[NeteaseArtist] 未找到可用艺术家图片: {0}", name);
                    return images;
                }

                _logger.Info("[NeteaseArtist] 图片候选={0} 张，首张(自动刮削)={1}", images.Count, images[0].Url);

                return images;
            }
            catch (Exception ex)
            {
                _logger.ErrorException("[NeteaseArtist] 获取艺术家图片失败: {0}", ex, name);
                return new List<RemoteImageInfo>();
            }
        }

        public Task<HttpResponseInfo> GetImageResponse(string url, CancellationToken cancellationToken)
        {
            _logger.Info("[NeteaseArtist] 下载艺术家图片: {0}", url);

            if (!string.IsNullOrEmpty(url)
                && (url.IndexOf("gtimg", StringComparison.OrdinalIgnoreCase) >= 0
                    || url.IndexOf("y.qq.com", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                return _qqClient.GetImageResponseAsync(url, cancellationToken);
            }

            return _client.GetImageResponseAsync(url, cancellationToken);
        }

        private static string GetExistingProviderId(BaseItem item, string key)
        {
            if (item == null || item.ProviderIds == null)
            {
                return null;
            }

            string id;
            return item.ProviderIds.TryGetValue(key, out id) ? id : null;
        }

        private static string AppendParameter(string url, string parameter)
        {
            if (url.IndexOf('?') >= 0)
            {
                var separator = url.EndsWith("?", StringComparison.Ordinal) || url.EndsWith("&", StringComparison.Ordinal)
                    ? string.Empty
                    : "&";
                return url + separator + parameter;
            }

            return url + "?" + parameter;
        }
    }
}
