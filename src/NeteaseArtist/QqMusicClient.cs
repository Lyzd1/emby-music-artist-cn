using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Common.Net;
using MediaBrowser.Model.Logging;
using MediaBrowser.Model.Serialization;
using NeteaseArtist.Models;

namespace NeteaseArtist
{
    /// <summary>
    /// QQ 音乐只读接口：smartbox 搜索歌手 mid + 艺人页 SSR（__INITIAL_DATA__）详情。
    /// </summary>
    internal sealed class QqMusicClient
    {
        private const string UserAgent =
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

        private const string Referer = "https://y.qq.com/";

        /// <summary>读取 HTML 的上限（字符）。艺人页约 80KB，2MB 足够。</summary>
        private const int MaxHtmlChars = 2 * 1024 * 1024;

        // 实测页面：window.__INITIAL_DATA__ ={...}</script>（没有分号，JSON 内含裸 undefined）。
        private static readonly Regex InitialDataRegex = new Regex(
            @"__INITIAL_DATA__\s*=\s*(\{.*?\})\s*;?\s*</script>",
            RegexOptions.Singleline | RegexOptions.Compiled);

        // SPEC2 描述的形式：__INITIAL_DATA__ ={...};（带分号）作为回退。
        private static readonly Regex InitialDataFallbackRegex = new Regex(
            @"__INITIAL_DATA__\s*=\s*(\{.*?\});",
            RegexOptions.Singleline | RegexOptions.Compiled);

        // 页面 JSON 中会出现 JS 的裸 undefined（非法 JSON），替换成 null。
        private static readonly Regex BareUndefinedRegex = new Regex(
            @"([:,\[])\s*undefined\b",
            RegexOptions.Compiled);

        private static readonly Regex PicSizeRegex = new Regex(@"R\d+x\d+", RegexOptions.Compiled);

        private readonly IHttpClient _httpClient;
        private readonly IJsonSerializer _jsonSerializer;
        private readonly ILogger _logger;

        public QqMusicClient(IHttpClient httpClient, IJsonSerializer jsonSerializer, ILogger logger)
        {
            _httpClient = httpClient;
            _jsonSerializer = jsonSerializer;
            _logger = logger;
        }

        /// <summary>
        /// GET https://c.y.qq.com/splcloud/fcgi-bin/smartbox_new.fcg?key={name}&amp;format=json
        /// 解析 data.singer.itemlist[]。
        /// </summary>
        public async Task<IReadOnlyList<QqSingerDto>> SearchSingersAsync(string name, CancellationToken cancellationToken)
        {
            var url = "https://c.y.qq.com/splcloud/fcgi-bin/smartbox_new.fcg?key="
                      + Uri.EscapeDataString(name ?? string.Empty) + "&format=json";

            _logger.Info("[NeteaseArtist] QQ 搜索歌手: {0}", name);
            _logger.Info("[NeteaseArtist] QQ 搜索 URL: {0}", url);

            var json = await GetStringAsync(url, cancellationToken).ConfigureAwait(false);
            if (string.IsNullOrEmpty(json))
            {
                _logger.Info("[NeteaseArtist] QQ 搜索 \"{0}\" 返回空响应", name);
                return new List<QqSingerDto>();
            }

            var response = _jsonSerializer.DeserializeFromString<QqSmartboxResponse>(json);
            var singers = response != null && response.data != null && response.data.singer != null
                ? response.data.singer.itemlist
                : null;

            if (singers == null || singers.Count == 0)
            {
                _logger.Info("[NeteaseArtist] QQ 搜索 \"{0}\" 未找到歌手", name);
                return new List<QqSingerDto>();
            }

            _logger.Info("[NeteaseArtist] QQ 搜索 \"{0}\" 返回 {1} 位歌手", name, singers.Count);
            return singers;
        }

        /// <summary>
        /// GET https://y.qq.com/n/ryqq_v2/singer/{mid}，解析 window.__INITIAL_DATA__.singerDetail。
        /// 无 SSR 数据时返回 null（不抛异常）。
        /// </summary>
        public async Task<QqSingerDetail> GetSingerDetailAsync(string mid, CancellationToken cancellationToken)
        {
            var url = "https://y.qq.com/n/ryqq_v2/singer/" + Uri.EscapeDataString(mid ?? string.Empty);

            _logger.Info("[NeteaseArtist] QQ 获取歌手详情: mid={0}", mid);
            _logger.Info("[NeteaseArtist] QQ 详情 URL: {0}", url);

            var html = await GetStringAsync(url, cancellationToken, acceptHtml: true, maxChars: MaxHtmlChars)
                .ConfigureAwait(false);

            if (string.IsNullOrEmpty(html))
            {
                _logger.Info("[NeteaseArtist] QQ 歌手 {0} 页面返回空内容", mid);
                return null;
            }

            var markerIndex = html.IndexOf("__INITIAL_DATA__", StringComparison.Ordinal);
            if (markerIndex < 0)
            {
                // 被反爬 / 页面改版：记录日志并返回 null，绝不抛异常。
                _logger.Info("[NeteaseArtist] QQ 歌手 {0} 页面未找到 __INITIAL_DATA__（可能被反爬）", mid);
                return null;
            }

            var segment = html.Substring(markerIndex);
            var match = InitialDataRegex.Match(segment);
            if (!match.Success)
            {
                match = InitialDataFallbackRegex.Match(segment);
            }

            if (!match.Success)
            {
                _logger.Info("[NeteaseArtist] QQ 歌手 {0} 页面无法提取 __INITIAL_DATA__ JSON", mid);
                return null;
            }

            var json = BareUndefinedRegex.Replace(match.Groups[1].Value, "$1 null");
            var pageData = _jsonSerializer.DeserializeFromString<QqSingerPageData>(json);
            var detail = pageData != null ? pageData.singerDetail : null;

            if (detail == null)
            {
                _logger.Info("[NeteaseArtist] QQ 歌手 {0} 页面中未解析到 singerDetail", mid);
                return null;
            }

            var overview = CleanDetailText(detail.shortdesc);
            if (string.IsNullOrWhiteSpace(overview))
            {
                overview = CleanDetailText(detail.ex_info != null ? detail.ex_info.desc : null);
            }

            var detailName = detail.basic_info != null ? detail.basic_info.name : null;
            var pic = detail.pic != null ? detail.pic.pic : null;

            _logger.Info("[NeteaseArtist] QQ 歌手 {0} 详情获取完成: name={1}, 简介长度={2}, pic={3}",
                mid, detailName, overview != null ? overview.Length : 0, pic);

            return new QqSingerDetail
            {
                basic_info = detail.basic_info,
                ex_info = detail.ex_info,
                shortdesc = overview,
                pic = detail.pic
            };
        }

        public Task<HttpResponseInfo> GetImageResponseAsync(string url, CancellationToken cancellationToken)
        {
            var options = new HttpRequestOptions
            {
                Url = url,
                UserAgent = UserAgent,
                Referer = Referer,
                TimeoutMs = NeteaseConstants.TimeoutMs,
                EnableHttpCompression = true,
                CancellationToken = cancellationToken
            };

            return _httpClient.GetResponse(options);
        }

        /// <summary>
        /// 规范头像 URL：smartbox 实测返回 T001R150x150，统一改为 T001R300x300；
        /// 缺失时按 mid 拼接。
        /// </summary>
        public static string NormalizeSingerPic(QqSingerDto singer)
        {
            if (singer == null)
            {
                return null;
            }

            if (!string.IsNullOrWhiteSpace(singer.pic))
            {
                return PicSizeRegex.Replace(singer.pic, "R300x300");
            }

            if (!string.IsNullOrWhiteSpace(singer.mid))
            {
                return "http://y.gtimg.cn/music/photo_new/T001R300x300M000" + singer.mid + ".jpg";
            }

            return null;
        }

        private async Task<string> GetStringAsync(
            string url,
            CancellationToken cancellationToken,
            bool acceptHtml = false,
            int maxChars = 1024 * 1024)
        {
            var options = new HttpRequestOptions
            {
                Url = url,
                UserAgent = UserAgent,
                Referer = Referer,
                TimeoutMs = NeteaseConstants.TimeoutMs,
                EnableHttpCompression = true,
                CancellationToken = cancellationToken
            };

            if (acceptHtml)
            {
                options.RequestHeaders["Accept"] = "text/html";
            }

            using (var stream = await _httpClient.Get(options).ConfigureAwait(false))
            {
                if (stream == null)
                {
                    return null;
                }

                using (var reader = new StreamReader(stream))
                {
                    var builder = new StringBuilder();
                    var buffer = new char[8192];
                    int read;
                    while ((read = await reader.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false)) > 0)
                    {
                        var remaining = maxChars - builder.Length;
                        if (remaining <= 0)
                        {
                            break;
                        }

                        builder.Append(buffer, 0, Math.Min(read, remaining));
                    }

                    return builder.ToString();
                }
            }
        }

        /// <summary>QQ 的 shortdesc 偶尔含 HTML 片段，转成纯文本给 Emby Overview 使用。</summary>
        private static string CleanDetailText(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            if (text.IndexOf('<') >= 0)
            {
                text = Regex.Replace(text, @"<\s*br\s*/?\s*>", "\n", RegexOptions.IgnoreCase);
                text = Regex.Replace(text, @"<\s*/\s*p\s*>", "\n", RegexOptions.IgnoreCase);
                text = Regex.Replace(text, "<[^>]+>", string.Empty);
                text = text.Replace("&nbsp;", " ")
                    .Replace("&lt;", "<")
                    .Replace("&gt;", ">")
                    .Replace("&quot;", "\"")
                    .Replace("&#39;", "'")
                    .Replace("&amp;", "&");
            }

            return text.Trim();
        }
    }

    /// <summary>QQ 歌手择优：同名 &gt; 包含 &gt; 按 smartbox 原始相关度顺序。</summary>
    internal static class QqArtistMatcher
    {
        public static QqSingerDto PickBest(IReadOnlyList<QqSingerDto> singers, string libraryName)
        {
            if (singers == null || singers.Count == 0)
            {
                return null;
            }

            var target = libraryName != null ? libraryName.Trim() : string.Empty;
            QqSingerDto best = null;
            var bestScore = -1;

            foreach (var singer in singers)
            {
                if (singer == null || string.IsNullOrWhiteSpace(singer.mid))
                {
                    continue;
                }

                var score = 0;
                var singerName = singer.name != null ? singer.name.Trim() : string.Empty;

                if (singerName.Length > 0 && target.Length > 0)
                {
                    if (string.Equals(singerName, target, StringComparison.OrdinalIgnoreCase))
                    {
                        score = 100;
                    }
                    else if (singerName.IndexOf(target, StringComparison.OrdinalIgnoreCase) >= 0
                             || target.IndexOf(singerName, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        score = 70;
                    }
                }

                // 严格大于才替换：同分时保留 smartbox 排序更靠前的结果。
                if (score > bestScore)
                {
                    best = singer;
                    bestScore = score;
                }
            }

            return best;
        }
    }
}
