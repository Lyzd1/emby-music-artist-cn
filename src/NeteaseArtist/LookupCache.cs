using System;
using System.Collections.Concurrent;

namespace NeteaseArtist
{
    /// <summary>
    /// 进程内详情缓存：按“源 + ProviderId”记住已成功获取的歌手详情，避免 Emby
    /// 反复刷新元数据（MediaInfoKeeper 定时刷新、文件变动、播放等）时每次都去
    /// 网易云 / QQ 音乐重新请求。
    /// 只缓存成功结果；进程重启后自动失效，届时每个歌手最多重新抓一次。
    /// </summary>
    internal static class LookupCache<T> where T : class
    {
        /// <summary>缓存有效期；歌手资料变动很慢，7 天足够。</summary>
        private static readonly TimeSpan Ttl = TimeSpan.FromDays(7);

        private sealed class Entry
        {
            public T Value { get; set; }

            public DateTime ExpiresAt { get; set; }
        }

        private static readonly ConcurrentDictionary<string, Entry> Items =
            new ConcurrentDictionary<string, Entry>(StringComparer.Ordinal);

        public static bool TryGet(string key, out T value)
        {
            value = null;

            if (string.IsNullOrEmpty(key))
            {
                return false;
            }

            Entry entry;
            if (!Items.TryGetValue(key, out entry))
            {
                return false;
            }

            if (entry.ExpiresAt <= DateTime.UtcNow)
            {
                Items.TryRemove(key, out _);
                return false;
            }

            value = entry.Value;
            return value != null;
        }

        public static void Set(string key, T value)
        {
            if (string.IsNullOrEmpty(key) || value == null)
            {
                return;
            }

            Items[key] = new Entry
            {
                Value = value,
                ExpiresAt = DateTime.UtcNow.Add(Ttl)
            };
        }
    }
}
