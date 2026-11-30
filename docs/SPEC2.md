# 增补需求（第二轮）
在现有 NeteaseArtist 插件上增加 **QQ 音乐** 作为第二个数据源，并实现简介语言择优。

## 已实测的 QQ 音乐接口（务必照此实现，已用 curl 验证可用）
1) 搜索艺人 mid：
   GET https://c.y.qq.com/splcloud/fcgi-bin/smartbox_new.fcg?key={Uri.EscapeDataString(name)}&format=json
   Header: 完整浏览器 UA + Referer: https://y.qq.com/
   解析 data.singer.itemlist[]：{ mid, name, pic }（pic 形如 http://y.gtimg.cn/music/photo_new/T001R300x300M000{mid}.jpg）
2) 艺人详情（含中文简介）：直接请求艺人页 HTML，靠 SSR 数据
   GET https://y.qq.com/n/ryqq_v2/singer/{mid}
   Header 必须是完整浏览器 UA，例如：
   Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36
   + Referer: https://y.qq.com/ ，Accept: text/html
   返回 HTML 中包含 `window.__INITIAL_DATA__ ={...};`（注意等号后无空格也可有空格，JSON 可能被转义），
   用正则 `__INITIAL_DATA__\s*=\s*(\{.*?\});` 提取第一段 JSON，再用 IJsonSerializer 反序列化。
   需要的字段：
   - singerDetail.ex_info.desc —— 中文简介（优里实测：「優里（ゆうり、Yuuri），日本男性唱作歌手……」）
   - singerDetail.shortdesc —— 更长的中文资料（资料卡+简介+从艺历程，长度可达数千字），优先用它，desc 兜底
   - singerDetail.pic.pic —— 头像 URL（300x300）
   - singerDetail.basic_info.name —— 名称（形如「優里 (ゆうり)」）
   注意 JSON 里 url 字段可能带 \u002F 转义，反序列化后自然正确；HTML 可能很大（80KB），读取上限 2MB 即可。
   若 HTML 里没有 __INITIAL_DATA__（被反爬），记日志并回退到 ex_info.desc 不可得 → 返回 null，不抛异常。

## 语言择优（用户明确要求）
优先级：**中文 > 英文 > 其他语言**
- 判定中文：简介文本中 CJK 汉字（\u4e00-\u9fff）数量 >= 20 且占比 >= 15%。
- 判定英文：无中文，且 ASCII 字母占比 >= 60%，且日文假名数量为 0。
- 其他：其余情况（如日文）。
实现：同时获取两个源的简介，按上述优先级选第一个满足的；同语言时优先更长的文本；都没有则用网易云原文。
日志里打出一行：`[NeteaseArtist] 简介来源=Netease|QQ 语言=zh|en|other 长度=N`。

## 图片择优
两源头像都取到后：优先网易云 picUrl（可加 ?param=800y800 取大图）；失败/为空用 QQ 的 T001R300x300 图。
若艺人已带 ProviderIds["QQMusicSinger"]，直接用它取详情。

## UI 与兼容
- 插件 Name 保持单一，改为 "中文音乐资料（网易云/QQ）"，这样后台「元数据下载器」和图片搜索「Source」下拉里只出现一项。
- ProviderIds 写入：NeteaseArtist / QQMusicSinger（都写，便于下次免搜索）。
- 其余约束同 SPEC.md（netstandard2.0、4.9.1.90、异常吞掉+日志、10s 超时）。
- 编译通过后更新 README.md，加一节「QQ 音乐源 + 语言择优」，并列出两位艺人的实测结果（优里应取到 QQ 中文简介；陈婧霏应取到网易云中文简介）。
