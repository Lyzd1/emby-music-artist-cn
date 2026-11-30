using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Common.Net;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Logging;
using MediaBrowser.Model.Providers;
using MediaBrowser.Model.Serialization;
using NeteaseArtist.Models;

namespace NeteaseArtist
{
    /// <summary>
    /// 音乐艺术家元数据下载器：网易云音乐 + QQ 音乐双源，简介按 中文 &gt; 英文 &gt; 其他 择优。
    /// 作为 AudioDb / MusicBrainz 之后的补充（Order = 3）。
    /// </summary>
    public class MusicArtistMetadataProvider : IRemoteMetadataProvider<MusicArtist, ArtistInfo>, IHasOrder
    {
        private readonly ILogger _logger;
        private readonly NeteaseApiClient _client;
        private readonly QqMusicClient _qqClient;
        private readonly ArtistSourceResolver _resolver;

        public MusicArtistMetadataProvider(ILogManager logManager, IHttpClient httpClient, IJsonSerializer jsonSerializer)
        {
            _logger = logManager.GetLogger("NeteaseArtist");
            _client = new NeteaseApiClient(httpClient, jsonSerializer, _logger);
            _qqClient = new QqMusicClient(httpClient, jsonSerializer, _logger);
            _resolver = new ArtistSourceResolver(_client, _qqClient, _logger);
        }

        public string Name => NeteaseConstants.ProviderName;

        public int Order => 3;

        public async Task<IEnumerable<RemoteSearchResult>> GetSearchResults(ArtistInfo searchInfo, CancellationToken cancellationToken)
        {
            var name = searchInfo != null ? searchInfo.Name : null;
            var results = new List<RemoteSearchResult>();

            try
            {
                var artists = await _client.SearchArtistsAsync(name, cancellationToken).ConfigureAwait(false);

                foreach (var artist in artists)
                {
                    if (artist == null)
                    {
                        continue;
                    }

                    var providerIds = new ProviderIdDictionary();
                    providerIds[NeteaseConstants.ProviderIdKey] = artist.id.ToString(CultureInfo.InvariantCulture);

                    results.Add(new RemoteSearchResult
                    {
                        Name = artist.name,
                        ImageUrl = ArtistMatcher.PickImageUrl(artist),
                        SearchProviderName = Name,
                        ProviderIds = providerIds
                    });
                }
            }
            catch (Exception ex)
            {
                // 单源失败不影响另一个源，也绝不抛给 Emby。
                _logger.ErrorException("[NeteaseArtist] 网易云搜索失败: {0}", ex, name);
            }

            try
            {
                var singers = await _qqClient.SearchSingersAsync(name, cancellationToken).ConfigureAwait(false);

                foreach (var singer in singers)
                {
                    if (singer == null || string.IsNullOrWhiteSpace(singer.mid))
                    {
                        continue;
                    }

                    var providerIds = new ProviderIdDictionary();
                    providerIds[NeteaseConstants.QqProviderIdKey] = singer.mid;

                    results.Add(new RemoteSearchResult
                    {
                        Name = singer.name,
                        ImageUrl = QqMusicClient.NormalizeSingerPic(singer),
                        SearchProviderName = Name,
                        ProviderIds = providerIds
                    });
                }
            }
            catch (Exception ex)
            {
                _logger.ErrorException("[NeteaseArtist] QQ 搜索失败: {0}", ex, name);
            }

            _logger.Info("[NeteaseArtist] 合并搜索结果共 {0} 条: {1}", results.Count, name);
            return results;
        }

        public async Task<MetadataResult<MusicArtist>> GetMetadata(ArtistInfo info, CancellationToken cancellationToken)
        {
            var name = info != null ? info.Name : null;

            try
            {
                var existingNeteaseId = GetExistingProviderId(info, NeteaseConstants.ProviderIdKey);
                var existingQqMid = GetExistingProviderId(info, NeteaseConstants.QqProviderIdKey);

                // 先解析 QQ，用其歌手名（如“優里 (ゆうり)”）作为网易云匹配的补充目标名，
                // 可纠正繁简差异导致的误匹配。
                var qq = await _resolver.LoadQqAsync(existingQqMid, name, cancellationToken).ConfigureAwait(false);
                var matchTargets = NameVariantBuilder.Build(name, qq != null ? qq.Name : null);
                var netease = await _resolver.LoadNeteaseAsync(existingNeteaseId, name, matchTargets, cancellationToken).ConfigureAwait(false);

                var neteaseId = netease != null ? netease.Id : existingNeteaseId;
                var qqMid = qq != null ? qq.Mid : existingQqMid;

                if (string.IsNullOrWhiteSpace(neteaseId) && string.IsNullOrWhiteSpace(qqMid))
                {
                    _logger.Info("[NeteaseArtist] 两个源均未匹配到艺术家，返回空结果: {0}", name);
                    return new MetadataResult<MusicArtist>();
                }

                var candidates = new List<OverviewCandidate>();

                // 网易云只用 briefDesc（简短官方简介），不使用 introduction（长篇年表）。
                if (netease != null && netease.Detail != null)
                {
                    var neteaseIntro = IntroText.Trim(netease.Detail.briefDesc);
                    if (!string.IsNullOrWhiteSpace(neteaseIntro))
                    {
                        candidates.Add(new OverviewCandidate("Netease", neteaseIntro));
                    }
                }

                // QQ 的 shortdesc 是“资料卡 + 简介 + 从艺历程”的拼接，只取“简介：”那一段；
                // 取不到时退回 ex_info.desc（官方短简介）。
                if (qq != null && qq.Detail != null)
                {
                    var qqFallback = qq.Detail.ex_info != null ? qq.Detail.ex_info.desc : null;
                    var qqIntro = IntroText.FromQqShortDesc(qq.Detail.shortdesc, qqFallback);
                    if (!string.IsNullOrWhiteSpace(qqIntro))
                    {
                        candidates.Add(new OverviewCandidate("QQ", qqIntro));
                    }
                }

                var chosen = OverviewSelector.Select(candidates);
                if (chosen != null)
                {
                    _logger.Info("[NeteaseArtist] 简介来源={0} 语言={1} 长度={2}",
                        chosen.Source, LanguageDetector.ToCode(chosen.Language), chosen.Text.Length);
                }
                else
                {
                    // 简介为空时仍标记 HasMetadata，避免 Emby 反复刷新。
                    _logger.Info("[NeteaseArtist] 简介来源=None 语言=other 长度=0: {0}", name);
                }

                var result = new MetadataResult<MusicArtist>
                {
                    HasMetadata = true,
                    Item = new MusicArtist()
                };

                // 刻意不设置 Item.Name：保持媒体库内已有的艺术家名称，不做改名。
                if (chosen != null)
                {
                    result.Item.Overview = chosen.Text;
                }

                if (!string.IsNullOrWhiteSpace(neteaseId))
                {
                    result.Item.ProviderIds[NeteaseConstants.ProviderIdKey] = neteaseId;
                }

                if (!string.IsNullOrWhiteSpace(qqMid))
                {
                    result.Item.ProviderIds[NeteaseConstants.QqProviderIdKey] = qqMid;
                }

                return result;
            }
            catch (Exception ex)
            {
                _logger.ErrorException("[NeteaseArtist] 获取艺术家元数据失败: {0}", ex, name);
                return new MetadataResult<MusicArtist>();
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

        private static string GetExistingProviderId(ArtistInfo info, string key)
        {
            if (info == null || info.ProviderIds == null)
            {
                return null;
            }

            string id;
            return info.ProviderIds.TryGetValue(key, out id) ? id : null;
        }
    }
}
