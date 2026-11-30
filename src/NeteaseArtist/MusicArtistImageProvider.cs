using System;
using System.Collections.Generic;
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

                string url = null;
                string source = null;

                if (netease != null && !string.IsNullOrWhiteSpace(netease.PicUrl))
                {
                    // img1v1Url 本身是 1152×1152 原图，直接使用；picUrl 为旧横向图时才追加缩放参数。
                    url = netease.PicUrl.IndexOf("img1v1", StringComparison.OrdinalIgnoreCase) >= 0
                        ? netease.PicUrl
                        : AppendParameter(netease.PicUrl, "param=800y800");
                    source = "Netease";
                }
                else if (qq != null && !string.IsNullOrWhiteSpace(qq.PicUrl))
                {
                    url = qq.PicUrl;
                    source = "QQ";
                }

                if (string.IsNullOrWhiteSpace(url))
                {
                    _logger.Info("[NeteaseArtist] 未找到可用艺术家图片: {0}", name);
                    return new List<RemoteImageInfo>();
                }

                _logger.Info("[NeteaseArtist] 图片来源={0} url={1}", source, url);

                return new List<RemoteImageInfo>
                {
                    new RemoteImageInfo
                    {
                        Url = url,
                        Type = ImageType.Primary,
                        ProviderName = Name,
                        Language = "zh"
                    }
                };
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
