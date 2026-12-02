using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Model.Logging;
using NeteaseArtist.Models;

namespace NeteaseArtist
{
    internal sealed class NeteaseArtistLookup
    {
        public string Id { get; set; }

        public NeteaseArtistDto Detail { get; set; }

        public string PicUrl { get; set; }
    }

    internal sealed class QqSingerLookup
    {
        public string Mid { get; set; }

        /// <summary>QQ 侧歌手名（详情 basic_info.name，缺失时用搜索结果名）。</summary>
        public string Name { get; set; }

        public QqSingerDetail Detail { get; set; }

        public string PicUrl { get; set; }
    }

    /// <summary>
    /// 两个源的“取详情”逻辑：已有 ProviderId 直接取详情，否则按名称搜索 + 择优。
    /// 每个源独立 try/catch，单源失败不影响另一个源。
    /// </summary>
    internal sealed class ArtistSourceResolver
    {
        private readonly NeteaseApiClient _netease;
        private readonly QqMusicClient _qq;
        private readonly ILogger _logger;

        public ArtistSourceResolver(NeteaseApiClient netease, QqMusicClient qq, ILogger logger)
        {
            _netease = netease;
            _qq = qq;
            _logger = logger;
        }

        public async Task<NeteaseArtistLookup> LoadNeteaseAsync(
            string existingId,
            string name,
            IReadOnlyList<string> matchTargets,
            CancellationToken cancellationToken)
        {
            try
            {
                if (matchTargets == null || matchTargets.Count == 0)
                {
                    matchTargets = new[] { name };
                }

                var id = existingId;
                NeteaseArtistDto searchHit = null;

                if (!string.IsNullOrWhiteSpace(id))
                {
                    NeteaseArtistLookup cached;
                    if (LookupCache<NeteaseArtistLookup>.TryGet(NeteaseCacheKey(id), out cached))
                    {
                        _logger.Info("[NeteaseArtist] 缓存命中网易云详情: name={0}, id={1}，跳过网络请求", name, id);
                        return cached;
                    }

                    _logger.Info("[NeteaseArtist] 使用已有网易云 ProviderId: name={0}, id={1}", name, id);
                }
                else
                {
                    if (string.IsNullOrWhiteSpace(name))
                    {
                        return null;
                    }

                    _logger.Info("[NeteaseArtist] 网易云按名称搜索并择优: {0} (匹配目标: {1})",
                        name, string.Join(" / ", matchTargets));
                    var artists = await _netease.SearchArtistsAsync(name, cancellationToken).ConfigureAwait(false);
                    searchHit = ArtistMatcher.PickBest(artists, matchTargets);

                    if (searchHit == null || searchHit.id <= 0)
                    {
                        _logger.Info("[NeteaseArtist] 网易云未匹配到艺术家: {0}", name);
                        return null;
                    }

                    id = searchHit.id.ToString(CultureInfo.InvariantCulture);
                    _logger.Info("[NeteaseArtist] 网易云选定艺术家: name={0}, id={1}, albumSize={2}, musicSize={3}",
                        searchHit.name, id, searchHit.albumSize, searchHit.musicSize);
                }

                var detail = await _netease.GetArtistDetailAsync(id, cancellationToken).ConfigureAwait(false);

                // 头像优先 img1v1Url（网易云 App 显示的方形头像），其次 picUrl。
                var picUrl = detail != null ? ArtistMatcher.PickImageUrl(detail) : null;
                if (string.IsNullOrWhiteSpace(picUrl) && searchHit != null)
                {
                    picUrl = ArtistMatcher.PickImageUrl(searchHit);
                }

                var lookup = new NeteaseArtistLookup
                {
                    Id = id,
                    Detail = detail,
                    PicUrl = picUrl
                };

                LookupCache<NeteaseArtistLookup>.Set(NeteaseCacheKey(id), lookup);
                return lookup;
            }
            catch (Exception ex)
            {
                _logger.ErrorException("[NeteaseArtist] 网易云获取失败: {0}", ex, name);
                return null;
            }
        }

        public async Task<QqSingerLookup> LoadQqAsync(string existingMid, string name, CancellationToken cancellationToken)
        {
            try
            {
                var mid = existingMid;
                QqSingerDto searchHit = null;

                if (!string.IsNullOrWhiteSpace(mid))
                {
                    QqSingerLookup cached;
                    if (LookupCache<QqSingerLookup>.TryGet(QqCacheKey(mid), out cached))
                    {
                        _logger.Info("[NeteaseArtist] 缓存命中 QQ 歌手详情: name={0}, mid={1}，跳过网络请求", name, mid);
                        return cached;
                    }

                    _logger.Info("[NeteaseArtist] 使用已有 QQMusicSinger ProviderId: name={0}, mid={1}", name, mid);
                }
                else
                {
                    if (string.IsNullOrWhiteSpace(name))
                    {
                        return null;
                    }

                    _logger.Info("[NeteaseArtist] QQ 按名称搜索并择优: {0}", name);
                    var singers = await _qq.SearchSingersAsync(name, cancellationToken).ConfigureAwait(false);
                    searchHit = QqArtistMatcher.PickBest(singers, name);

                    if (searchHit == null || string.IsNullOrWhiteSpace(searchHit.mid))
                    {
                        _logger.Info("[NeteaseArtist] QQ 未匹配到歌手: {0}", name);
                        return null;
                    }

                    mid = searchHit.mid;
                    _logger.Info("[NeteaseArtist] QQ 选定歌手: name={0}, mid={1}", searchHit.name, mid);
                }

                var detail = await _qq.GetSingerDetailAsync(mid, cancellationToken).ConfigureAwait(false);

                var picUrl = detail != null && detail.pic != null ? detail.pic.pic : null;
                if (string.IsNullOrWhiteSpace(picUrl) && searchHit != null)
                {
                    picUrl = QqMusicClient.NormalizeSingerPic(searchHit);
                }

                var qqName = detail != null && detail.basic_info != null
                    ? detail.basic_info.name
                    : (searchHit != null ? searchHit.name : null);

                var lookup = new QqSingerLookup
                {
                    Mid = mid,
                    Name = qqName,
                    Detail = detail,
                    PicUrl = picUrl
                };

                LookupCache<QqSingerLookup>.Set(QqCacheKey(mid), lookup);
                return lookup;
            }
            catch (Exception ex)
            {
                _logger.ErrorException("[NeteaseArtist] QQ 获取失败: {0}", ex, name);
                return null;
            }
        }

        private static string NeteaseCacheKey(string id)
        {
            return string.IsNullOrWhiteSpace(id) ? null : "netease:" + id;
        }

        private static string QqCacheKey(string mid)
        {
            return string.IsNullOrWhiteSpace(mid) ? null : "qq:" + mid;
        }
    }
}
