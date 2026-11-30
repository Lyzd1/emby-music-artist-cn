namespace NeteaseArtist
{
    /// <summary>
    /// 网易云接口相关的公共常量。
    /// </summary>
    internal static class NeteaseConstants
    {
        /// <summary>
        /// 插件 / 下载器在 Emby 中展示的名字（单一 Name，两个源合并在一个下载器里）。
        /// </summary>
        public const string ProviderName = "中文音乐资料（网易云/QQ）";

        /// <summary>
        /// 写入 ProviderIds 的网易云键名。
        /// </summary>
        public const string ProviderIdKey = "NeteaseArtist";

        /// <summary>
        /// 写入 ProviderIds 的 QQ 音乐键名（值为歌手 mid）。
        /// </summary>
        public const string QqProviderIdKey = "QQMusicSinger";

        /// <summary>
        /// 浏览器 UA（网易云接口对默认 UA 不友好）。
        /// </summary>
        public const string UserAgent =
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/122.0.0.0 Safari/537.36";

        /// <summary>
        /// 接口要求的 Referer，缺失时可能被拒绝。
        /// </summary>
        public const string Referer = "https://music.163.com/";

        /// <summary>
        /// 单次请求超时（毫秒）。
        /// </summary>
        public const int TimeoutMs = 10000;

        /// <summary>
        /// 搜索时每个关键字最多返回的结果数。
        /// </summary>
        public const int SearchLimit = 10;
    }
}
