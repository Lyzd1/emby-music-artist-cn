using System;
using System.Collections.Generic;
using NeteaseArtist.Models;

namespace NeteaseArtist
{
    /// <summary>
    /// 搜索结果打分与择优：完全同名 100、别名命中 90、包含关系 70，
    /// 其余按 albumSize / musicSize 降序兜底。
    /// </summary>
    internal static class ArtistMatcher
    {
        public static int Score(NeteaseArtistDto artist, string libraryName)
        {
            if (artist == null || string.IsNullOrWhiteSpace(libraryName))
            {
                return 0;
            }

            var target = libraryName.Trim();
            var artistName = artist.name;

            if (!string.IsNullOrWhiteSpace(artistName)
                && string.Equals(artistName.Trim(), target, StringComparison.OrdinalIgnoreCase))
            {
                return 100;
            }

            foreach (var alias in GetAliases(artist))
            {
                if (string.Equals(alias, target, StringComparison.OrdinalIgnoreCase))
                {
                    return 90;
                }
            }

            // 包含关系只认主名字。别名只做完全匹配（如上）：实测把“优里”按别名包含
            // 误判到“宮内優里”（别名“宫内优里”），因此不再用别名做包含匹配。
            if (Contains(artistName, target))
            {
                return 70;
            }

            return 0;
        }

        /// <summary>
        /// 多目标名打分（取最高分）：库内名 + QQ 侧歌手名及其变体，可纠正繁简/别名差异。
        /// </summary>
        public static int Score(NeteaseArtistDto artist, IReadOnlyList<string> targets)
        {
            if (artist == null || targets == null)
            {
                return 0;
            }

            var best = 0;
            foreach (var target in targets)
            {
                var score = Score(artist, target);
                if (score > best)
                {
                    best = score;
                }

                if (best >= 100)
                {
                    break;
                }
            }

            return best;
        }

        public static NeteaseArtistDto PickBest(IReadOnlyList<NeteaseArtistDto> artists, string libraryName)
        {
            return PickBest(artists, new[] { libraryName });
        }

        public static NeteaseArtistDto PickBest(IReadOnlyList<NeteaseArtistDto> artists, IReadOnlyList<string> targets)
        {
            if (artists == null || artists.Count == 0)
            {
                return null;
            }

            NeteaseArtistDto best = null;
            var bestScore = int.MinValue;
            var bestAlbumSize = int.MinValue;
            var bestMusicSize = int.MinValue;

            foreach (var artist in artists)
            {
                if (artist == null)
                {
                    continue;
                }

                var score = Score(artist, targets);

                // 依次比较：匹配分 -> 专辑数 -> 歌曲数，均降序；完全相同时保留先出现者。
                var better = score > bestScore
                             || (score == bestScore && artist.albumSize > bestAlbumSize)
                             || (score == bestScore && artist.albumSize == bestAlbumSize && artist.musicSize > bestMusicSize);

                if (better)
                {
                    best = artist;
                    bestScore = score;
                    bestAlbumSize = artist.albumSize;
                    bestMusicSize = artist.musicSize;
                }
            }

            return best;
        }

        /// <summary>
        /// 取头像地址：优先 img1v1Url（网易云 App 显示的方形艺人头像，1152×1152），
        /// 其次 picUrl（旧版横向图，799×649），最后 cover。
        /// </summary>
        public static string PickImageUrl(NeteaseArtistDto artist)
        {
            if (artist == null)
            {
                return null;
            }

            if (!string.IsNullOrWhiteSpace(artist.img1v1Url))
            {
                return artist.img1v1Url;
            }

            if (!string.IsNullOrWhiteSpace(artist.picUrl))
            {
                return artist.picUrl;
            }

            return artist.cover;
        }

        private static IEnumerable<string> GetAliases(NeteaseArtistDto artist)
        {
            if (artist.alias != null)
            {
                foreach (var alias in artist.alias)
                {
                    if (!string.IsNullOrWhiteSpace(alias))
                    {
                        yield return alias.Trim();
                    }
                }
            }

            if (artist.alia != null)
            {
                foreach (var alias in artist.alia)
                {
                    if (!string.IsNullOrWhiteSpace(alias))
                    {
                        yield return alias.Trim();
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(artist.trans))
            {
                yield return artist.trans.Trim();
            }
        }

        private static bool Contains(string candidate, string target)
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                return false;
            }

            var value = candidate.Trim();
            return value.IndexOf(target, StringComparison.OrdinalIgnoreCase) >= 0
                   || target.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }

    /// <summary>
    /// 生成网易云匹配目标名：库内名 + QQ 歌手名 + 去掉括号部分的主名 + 括号内名。
    /// 例：库内“优里” + QQ“優里 (ゆうり)” → 优里 / 優里 (ゆうり) / 優里 / ゆうり，
    /// 这样网易云的“優里”可 100 分命中，避免被“余优里”这类包含关系误判。
    /// </summary>
    internal static class NameVariantBuilder
    {
        public static IReadOnlyList<string> Build(string libraryName, string qqName)
        {
            var names = new List<string>();

            Add(names, libraryName);
            Add(names, qqName);

            if (!string.IsNullOrWhiteSpace(qqName))
            {
                var openIndex = qqName.IndexOfAny(new[] { '(', '（' });
                if (openIndex > 0)
                {
                    Add(names, qqName.Substring(0, openIndex));

                    var closeIndex = qqName.IndexOfAny(new[] { ')', '）' }, openIndex + 1);
                    if (closeIndex > openIndex)
                    {
                        Add(names, qqName.Substring(openIndex + 1, closeIndex - openIndex - 1));
                    }
                }
            }

            return names;
        }

        private static void Add(ICollection<string> names, string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return;
            }

            var trimmed = value.Trim();
            if (!names.Contains(trimmed))
            {
                names.Add(trimmed);
            }
        }
    }
}
