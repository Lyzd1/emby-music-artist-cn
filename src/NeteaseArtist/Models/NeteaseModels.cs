using System.Collections.Generic;

namespace NeteaseArtist.Models
{
    // 说明：属性名刻意与网易云返回的 JSON 字段保持完全一致（小驼峰），
    // 这样不依赖序列化器的大小写配置，ServiceStack / System.Text.Json 均可正确反序列化。

    /// <summary>
    /// /api/search/get/web?type=100 的返回体。
    /// </summary>
    public class SearchResponse
    {
        public int code { get; set; }

        public SearchResult result { get; set; }
    }

    /// <summary>
    /// 搜索返回的 result 节点。
    /// </summary>
    public class SearchResult
    {
        public int artistCount { get; set; }

        public List<NeteaseArtistDto> artists { get; set; }
    }

    /// <summary>
    /// 网易云艺术家（同时用于搜索结果与 /api/v1/artist/{id} 详情）。
    /// </summary>
    public class NeteaseArtistDto
    {
        public long id { get; set; }

        public string name { get; set; }

        /// <summary>
        /// 大图封面地址（需求指定优先使用它，而不是 img1v1Url）。
        /// </summary>
        public string picUrl { get; set; }

        /// <summary>
        /// 1:1 方形头像（App 显示的那张），通常比 picUrl 更新。
        /// </summary>
        public string img1v1Url { get; set; }

        /// <summary>picUrl 对应的图片 id（网易云递增编号，越大越新）。</summary>
        public long picId { get; set; }

        /// <summary>img1v1Url 对应的图片 id（网易云递增编号，越大越新）。</summary>
        public long img1v1Id { get; set; }

        /// <summary>
        /// 详情接口中有时使用 cover 字段。
        /// </summary>
        public string cover { get; set; }

        /// <summary>
        /// 简介（仅详情接口返回，可能为空）。
        /// </summary>
        public string briefDesc { get; set; }

        public List<string> alias { get; set; }

        /// <summary>
        /// 旧版接口的别名字段，与 alias 内容基本一致。
        /// </summary>
        public List<string> alia { get; set; }

        public string trans { get; set; }

        public int albumSize { get; set; }

        public int musicSize { get; set; }

        public int mvSize { get; set; }
    }

    /// <summary>
    /// /api/v1/artist/{id}?ext=true 的返回体：artist 在根节点。
    /// </summary>
    public class ArtistDetailResponse
    {
        public int code { get; set; }

        public string message { get; set; }

        public NeteaseArtistDto artist { get; set; }

        /// <summary>
        /// 兼容部分返回 data.artist 结构的接口。
        /// </summary>
        public ArtistDetailData data { get; set; }
    }

    public class ArtistDetailData
    {
        public NeteaseArtistDto artist { get; set; }
    }
}
