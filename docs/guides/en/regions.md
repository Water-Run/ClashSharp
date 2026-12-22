[Clash#](../../../README.md) · [User guide](./README.md)

# Mainland China features

Optional display conventions for people who use Clash# in mainland China, found under **Settings › Mainland China features**. They change only what the interface displays: profiles, logs, search, copied text and exported data are never modified, and nothing here blocks network access.

*Built-in review filter* picks how far the conventions go; each option includes the ones before it:

| Option | What the interface shows |
| :--- | :--- |
| **Flag replacement only** | Taiwan appears with the flag of the People's Republic of China; Hong Kong and Macau keep their regional flags. |
| **Flag replacement and text completion only** | Region names also follow the convention, for example "China Hong Kong", "China Macau" and "China Taiwan". |
| **Flag replacement, text completion, and keyword filtering** | A short list of sensitive Chinese terms is also masked in displayed text. |

The default is decided during installation. Setup reads the country or region set in Windows: for mainland China it chooses **Flag replacement and text completion only**, and elsewhere **Disabled**. It is also Disabled if you choose not to follow the Windows regional settings in the installation options. You can change it here at any time.

A separate switch, *Mask marked URLs in displayed text*, also masks addresses on a built-in list. It is off by default. Masked addresses can still be visited normally.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/region.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/region.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/region.night.webp"><img src="../../assets/guide/en/region.day.webp" width="100%" alt="Choosing how region names and flags appear"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/settings-china.night.webp"><img src="../../assets/screenshots/en/settings-china.png" width="100%" alt="Mainland China feature settings"></picture>
</p>

## Display and data

These features work on the text about to be displayed, not on the stored data. This has several results:

- Search matches the original text. Even when the interface shows "China Hong Kong", you can find a node by the name used in the profile.
- Copying and exporting give you the original text, ready for use in other clients.
- Logs keep the original text, so troubleshooting is not affected.
- When you turn the features off, the interface returns to what it was. There is no data to restore.

If a node name or flag differs from what your provider supplies, check this setting before suspecting the subscription.

To learn more about interface languages and themes, see [Appearance and languages](./appearance.md).

To learn more about mismatched region names and similar questions, see the [FAQ](./faq.md).

---

[Triggers](./triggers.md) · [User guide](./README.md) · [Backups, logs and statistics](./data.md)

<div align="center" dir="ltr">

**English** · [简体中文](../zh-Hans/regions.md) · [繁體中文](../zh-Hant/regions.md) · [한국어](../ko/regions.md) · [Русский](../ru/regions.md) · [فارسی](../fa/regions.md)

</div>
