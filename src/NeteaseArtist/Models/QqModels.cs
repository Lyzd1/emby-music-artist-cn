using System.Collections.Generic;

namespace NeteaseArtist.Models
{
    // 属性名与 QQ 音乐 JSON 字段保持完全一致（含 snake_case），避免依赖序列化器配置。

    /// <summary>
    /// smartbox_new.fcg 的返回体。
    /// </summary>
    public class QqSmartboxResponse
    {
        public int code { get; set; }

        public QqSmartboxData data { get; set; }
    }

    public class QqSmartboxData
    {
        public QqSingerSection singer { get; set; }
    }

    public class QqSingerSection
    {
        public int count { get; set; }

        public List<QqSingerDto> itemlist { get; set; }
    }

    public class QqSingerDto
    {
        public string mid { get; set; }

        public string name { get; set; }

        /// <summary>
        /// 头像地址，实测为 T001R150x150... 形式，使用时统一规范为 300x300。
        /// </summary>
        public string pic { get; set; }
    }

    /// <summary>
    /// 艺人页 HTML 中 window.__INITIAL_DATA__ 的根对象。
    /// </summary>
    public class QqSingerPageData
    {
        public QqSingerDetail singerDetail { get; set; }
    }

    public class QqSingerDetail
    {
        public QqBasicInfo basic_info { get; set; }

        public QqExInfo ex_info { get; set; }

        /// <summary>
        /// 资料卡 + 简介 + 从艺历程（纯文本，可长达数千字），优先使用。
        /// </summary>
        public string shortdesc { get; set; }

        public QqSingerPic pic { get; set; }
    }

    public class QqBasicInfo
    {
        public string name { get; set; }

        public string singer_mid { get; set; }
    }

    public class QqExInfo
    {
        /// <summary>
        /// 基础简介，shortdesc 为空时兜底。
        /// </summary>
        public string desc { get; set; }
    }

    public class QqSingerPic
    {
        public string pic { get; set; }
    }
}
