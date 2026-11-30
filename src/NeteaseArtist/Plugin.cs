using System;
using MediaBrowser.Common.Plugins;

namespace NeteaseArtist
{
    /// <summary>
    /// 插件入口。提供音乐艺术家元数据（简介）与图片（头像）刮削。
    /// 数据来源：网易云音乐 https://music.163.com 与 QQ 音乐 https://y.qq.com 。
    /// </summary>
    public class Plugin : BasePlugin
    {
        /// <summary>
        /// 插件固定 Id。
        /// </summary>
        private static readonly Guid PluginId = new Guid("891D85B4-9868-4E54-B373-512B57D0FBD2");

        public override Guid Id => PluginId;

        public override string Name => NeteaseConstants.ProviderName;

        public override string Description =>
            "从网易云音乐（music.163.com）与 QQ 音乐（y.qq.com）双源刮削音乐艺术家的简介与头像，简介按 中文 > 英文 > 其他 择优，作为 Emby 内置 AudioDb / MusicBrainz 的补充数据源。仅作用于艺术家层级，无配置页。";
    }
}
