[Clash#](../../../README-zh.md) · [使用指南](./README.md)

# 中国大陆特色功能

面向在中国大陆使用 Clash# 的可选显示规范，位于 **设置 › 中国大陆特色功能**。它们只改变界面的显示：配置、日志、搜索、复制内容与导出数据不会被修改，也不会阻止任何网络访问。

“内置审核过滤”决定规范的范围，后一项包含前一项的全部内容：

| 选项 | 界面显示 |
| :--- | :--- |
| **仅旗帜替换** | 台湾显示为中华人民共和国国旗；香港与澳门保留各自的区旗。 |
| **仅旗帜替换和文本补全** | 地区名称也遵循同一规范，例如“中国香港”“中国澳门”“中国台湾”。 |
| **旗帜替换, 文本补全和关键字过滤** | 显示文本中的一小批敏感中文词汇也会被遮盖。 |

默认值在安装时决定。安装器按 Windows 的国家或地区设置选择：中国大陆为“仅旗帜替换和文本补全”，其他地区为 **不启用**。安装选项中选择不跟随 Windows 区域设置时，同样为不启用。之后可随时在此更改。

另有独立开关“遮罩显示文本中的已标记 URL”，会遮盖内置名单中的地址，默认关闭。被遮盖的地址仍可正常访问。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/region.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/region.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/region.night.webp"><img src="../../assets/guide/zh-Hans/region.day.webp" width="100%" alt="选择地区名称与旗帜的显示方式"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/settings-china.night.webp"><img src="../../assets/screenshots/zh-Hans/settings-china.png" width="100%" alt="中国大陆特色功能设置"></picture>
</p>

## 显示与数据

这些功能处理的是即将显示的文字，不是存储的数据。由此带来几个结果：

- 搜索按原文匹配。界面显示“中国香港”时，搜索配置中原有的名称仍能找到。
- 复制与导出得到的是原文，可以直接用于其他客户端。
- 日志保留原文，排查问题时不会受到影响。
- 关闭功能后，界面恢复原样，没有数据需要还原。

节点名称或旗帜与订阅服务商提供的不一致时，先检查此处的设置，再怀疑订阅。

了解更多有关界面语言与主题的内容，参阅 [外观与语言](./appearance.md)。

了解更多有关地区显示不一致等问题的内容，参阅 [常见问题](./faq.md)。

---

[触发器](./triggers.md) · [使用指南](./README.md) · [备份、日志与统计](./data.md)

<div align="center" dir="ltr">

[English](../en/regions.md) · **简体中文** · [繁體中文](../zh-Hant/regions.md) · [한국어](../ko/regions.md) · [Русский](../ru/regions.md) · [فارسی](../fa/regions.md)

</div>
