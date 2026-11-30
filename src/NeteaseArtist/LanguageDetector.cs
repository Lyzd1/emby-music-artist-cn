using System.Collections.Generic;

namespace NeteaseArtist
{
    /// <summary>
    /// 简介文本语言判定：中文（CJK 数量 >= 20 且占比 >= 15%）、
    /// 英文（无中文、无假名，ASCII 字母占比 >= 60%）、其余归为 other。
    /// </summary>
    internal enum TextLanguage
    {
        Chinese = 0,
        English = 1,
        Other = 2
    }

    internal sealed class OverviewCandidate
    {
        public OverviewCandidate(string source, string text)
        {
            Source = source;
            Text = text;
            Language = LanguageDetector.Detect(text);
        }

        /// <summary>Netease 或 QQ。</summary>
        public string Source { get; private set; }

        public string Text { get; private set; }

        public TextLanguage Language { get; private set; }
    }

    internal static class LanguageDetector
    {
        public static TextLanguage Detect(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return TextLanguage.Other;
            }

            var cjk = 0;
            var kana = 0;
            var letters = 0;

            foreach (var c in text)
            {
                if (c >= '一' && c <= '鿿')
                {
                    cjk++;
                }
                else if (c >= '぀' && c <= 'ヿ')
                {
                    kana++;
                }

                if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z'))
                {
                    letters++;
                }
            }

            var length = text.Length;

            if (cjk >= 20 && (double)cjk / length >= 0.15)
            {
                return TextLanguage.Chinese;
            }

            if (cjk == 0 && kana == 0 && (double)letters / length >= 0.60)
            {
                return TextLanguage.English;
            }

            return TextLanguage.Other;
        }

        public static string ToCode(TextLanguage language)
        {
            switch (language)
            {
                case TextLanguage.Chinese:
                    return "zh";
                case TextLanguage.English:
                    return "en";
                default:
                    return "other";
            }
        }
    }

    /// <summary>
    /// 简介择优：中文 &gt; 英文 &gt; 其他；同语言保留先加入者（网易云 briefDesc 优先，其次 QQ 简介段），
    /// 同时忽略过短（&lt; 30 字）的候选。
    /// </summary>
    internal static class OverviewSelector
    {
        public static OverviewCandidate Select(IReadOnlyList<OverviewCandidate> candidates)
        {
            OverviewCandidate best = null;
            var bestRank = int.MaxValue;
            var bestLength = -1;

            foreach (var candidate in candidates)
            {
                if (candidate == null || string.IsNullOrWhiteSpace(candidate.Text))
                {
                    continue;
                }

                var rank = (int)candidate.Language;
                var length = candidate.Text.Length;

                if (length < 30)
                {
                    continue;
                }

                if (rank < bestRank || (rank == bestRank && bestLength < 0))
                {
                    best = candidate;
                    bestRank = rank;
                    bestLength = length;
                }
            }

            return best;
        }
    }
}
