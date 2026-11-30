using System;

namespace NeteaseArtist
{
    /// <summary>
    /// 简介文本清洗：把 QQ 的 shortdesc（资料卡 + 简介 + 从艺历程 拼接）压缩成
    /// “简介：…”那一段，避免把资料卡与从艺历程整段写进 Emby 的 Overview。
    /// </summary>
    internal static class IntroText
    {
        /// <summary>简介最大长度，超长截断，防止把整篇年表写进艺术家简介。</summary>
        private const int MaxLength = 600;

        /// <summary>
        /// 从 QQ shortdesc 中提取“简介：”到“从艺历程：”之间的正文；提取失败时返回 fallback（通常是 ex_info.desc）。
        /// </summary>
        public static string FromQqShortDesc(string shortdesc, string fallback)
        {
            if (string.IsNullOrWhiteSpace(shortdesc))
            {
                return Trim(fallback);
            }

            var start = shortdesc.IndexOf("简介：", StringComparison.Ordinal);
            if (start < 0)
            {
                return Trim(string.IsNullOrWhiteSpace(fallback) ? shortdesc : fallback);
            }

            start += "简介：".Length;
            var end = shortdesc.IndexOf("从艺历程", start, StringComparison.Ordinal);
            var segment = end > start
                ? shortdesc.Substring(start, end - start)
                : shortdesc.Substring(start);

            segment = segment.Trim().TrimEnd('：', ':', '，', ',').Trim();
            if (segment.Length < 20)
            {
                return Trim(string.IsNullOrWhiteSpace(fallback) ? shortdesc : fallback);
            }

            return Trim(segment);
        }

        /// <summary>清洗网易云简介：去掉多余空行，超长截断。</summary>
        public static string Trim(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            var normalized = text.Replace("\r\n", "\n").Trim();
            while (normalized.Contains("\n\n"))
            {
                normalized = normalized.Replace("\n\n", "\n");
            }

            if (normalized.Length > MaxLength)
            {
                normalized = normalized.Substring(0, MaxLength).TrimEnd() + "…";
            }

            return normalized;
        }
    }
}
