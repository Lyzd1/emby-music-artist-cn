using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Common.Net;
using MediaBrowser.Model.Logging;
using MediaBrowser.Model.Serialization;
using NeteaseArtist.Models;

namespace NeteaseArtist
{
    /// <summary>
    /// 封装网易云音乐搜索 / 艺术家详情两个只读接口。
    /// 所有请求都带浏览器 UA、Referer 和 10 秒超时；异常交由调用方统一捕获。
    /// </summary>
    internal sealed class NeteaseApiClient
    {
        private readonly IHttpClient _httpClient;
        private readonly IJsonSerializer _jsonSerializer;
        private readonly ILogger _logger;

        public NeteaseApiClient(IHttpClient httpClient, IJsonSerializer jsonSerializer, ILogger logger)
        {
            _httpClient = httpClient;
            _jsonSerializer = jsonSerializer;
            _logger = logger;
        }

        /// <summary>
        /// 按名称搜索艺术家。
        /// GET https://music.163.com/api/search/get/web?s={name}&amp;type=100&amp;offset=0&amp;limit=10
        /// </summary>
        public async Task<IReadOnlyList<NeteaseArtistDto>> SearchArtistsAsync(string name, CancellationToken cancellationToken)
        {
            var query = Uri.EscapeDataString(name ?? string.Empty);
            var url = "https://music.163.com/api/search/get/web?s=" + query
                      + "&type=100&offset=0&limit=" + NeteaseConstants.SearchLimit;

            _logger.Info("[NeteaseArtist] 搜索艺术家: {0}", name);
            _logger.Info("[NeteaseArtist] 搜索 URL: {0}", url);

            var json = await GetStringAsync(url, cancellationToken).ConfigureAwait(false);
            if (string.IsNullOrEmpty(json))
            {
                _logger.Info("[NeteaseArtist] 搜索 \"{0}\" 返回空响应", name);
                return new List<NeteaseArtistDto>();
            }

            var response = _jsonSerializer.DeserializeFromString<SearchResponse>(json);
            var artists = response != null && response.result != null ? response.result.artists : null;

            if (artists == null || artists.Count == 0)
            {
                _logger.Info("[NeteaseArtist] 搜索 \"{0}\" 未找到艺术家", name);
                return new List<NeteaseArtistDto>();
            }

            _logger.Info("[NeteaseArtist] 搜索 \"{0}\" 返回 {1} 位艺术家", name, artists.Count);
            return artists;
        }

        /// <summary>
        /// 按网易云艺术家 id 取详情（含 briefDesc / picUrl）。
        /// GET https://music.163.com/api/v1/artist/{id}?ext=true
        /// </summary>
        public async Task<NeteaseArtistDto> GetArtistDetailAsync(string id, CancellationToken cancellationToken)
        {
            var url = "https://music.163.com/api/v1/artist/" + Uri.EscapeDataString(id ?? string.Empty) + "?ext=true";

            _logger.Info("[NeteaseArtist] 获取艺术家详情: id={0}", id);
            _logger.Info("[NeteaseArtist] 详情 URL: {0}", url);

            var json = await GetStringAsync(url, cancellationToken).ConfigureAwait(false);
            if (string.IsNullOrEmpty(json))
            {
                _logger.Info("[NeteaseArtist] 艺术家 {0} 详情返回空响应", id);
                return null;
            }

            var response = _jsonSerializer.DeserializeFromString<ArtistDetailResponse>(json);
            var artist = response != null ? response.artist : null;
            if (artist == null && response != null && response.data != null)
            {
                artist = response.data.artist;
            }

            if (artist == null)
            {
                _logger.Info("[NeteaseArtist] 艺术家 {0} 详情中未解析到 artist 节点", id);
                return null;
            }

            var descLength = string.IsNullOrEmpty(artist.briefDesc) ? 0 : artist.briefDesc.Length;
            _logger.Info("[NeteaseArtist] 艺术家 {0} 详情获取完成: name={1}, 简介长度={2}, picUrl={3}",
                id, artist.name, descLength, artist.picUrl);

            return artist;
        }

        /// <summary>
        /// 直接下载图片（带 UA / Referer），流式返回给 Emby。
        /// </summary>
        public Task<HttpResponseInfo> GetImageResponseAsync(string url, CancellationToken cancellationToken)
        {
            var options = new HttpRequestOptions
            {
                Url = url,
                UserAgent = NeteaseConstants.UserAgent,
                Referer = NeteaseConstants.Referer,
                TimeoutMs = NeteaseConstants.TimeoutMs,
                EnableHttpCompression = true,
                CancellationToken = cancellationToken
            };

            return _httpClient.GetResponse(options);
        }

        private async Task<string> GetStringAsync(string url, CancellationToken cancellationToken)
        {
            var options = new HttpRequestOptions
            {
                Url = url,
                UserAgent = NeteaseConstants.UserAgent,
                Referer = NeteaseConstants.Referer,
                TimeoutMs = NeteaseConstants.TimeoutMs,
                EnableHttpCompression = true,
                CancellationToken = cancellationToken
            };

            using (var stream = await _httpClient.Get(options).ConfigureAwait(false))
            {
                if (stream == null)
                {
                    return null;
                }

                using (var reader = new StreamReader(stream))
                {
                    return await reader.ReadToEndAsync().ConfigureAwait(false);
                }
            }
        }
    }
}
