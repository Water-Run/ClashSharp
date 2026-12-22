[Clash#](../../../README-zh-Hant.md) · [使用指南](./README.md)

# 常見問題

<details>
<summary><b>WSL、終端或 Microsoft Store 應用無法透過代理存取網路</b></summary>
<br />

部分程式不會自動採用 Windows 系統代理。**設定 › Windows 整合** 可分別診斷 WSL、終端機和 Microsoft Store。變更環境變數後請重新開啟終端機。商店修正只調整 Microsoft Store 的本機回送豁免。
</details>

<details>
<summary><b>啟動時提示衝突</b></summary>
<br />

衝突檢查涵蓋四類情況：外部 mihomo 處理程序、代理埠被佔用、Windows 手動代理已開啟、存在其他 TUN 或 VPN 網路卡。對話方塊逐項說明，並對可安全處理的項目提供修復操作。TUN 與 VPN 網路卡僅作提示，Clash# 不會將其停用。可隨時在 **設定 › 啟動時** 中重新檢查。 結束處理程序會立即停止外部核心。若其他程式仍靠它連線，請先儲存工作並從原用戶端正常結束。
</details>

<details>
<summary><b>異常結束後，系統代理仍處於開啟狀態</b></summary>
<br />

Clash# 異常結束時，復原處理程序會立即還原仍歸 Clash# 所有的系統代理。若電腦在此之前已關閉，Clash# 將在下次啟動時檢查並清理殘留。另可在 **設定 › Windows 整合** 中註冊「登入時還原代理」，讓同樣的清理在 Windows 登入時執行，而不必等待 Clash# 啟動。
</details>

<details>
<summary><b>透明代理無法用於我的訂閱</b></summary>
<br />

透明代理服務使用自帶的 GeoData 檔案與一組固定的安全選項執行核心，因此不會採納設定檔裡的下載位址、額外監聽埠或認證資訊。Clash# 會自動略去無害的 GeoData 下載位址（`geox-url`）；若設定檔設定了無法託管的內容（例如 DNS 監聽或額外埠），會給出提示和支援程式碼。請移除該項，或關閉透明代理改用系統代理。
</details>

<details>
<summary><b>一次操作失敗後，之後的操作也都失敗</b></summary>
<br />

失敗的代理變更會被保留並如實報告，而不是當作已應用。切換模式或透明代理開關時，會將它作為你本次操作的一部分自動重試。**設定** 頁提示中的 **重試** 連結可在不改變其他內容的情況下完成同樣的事。
</details>

<details>
<summary><b>地區名稱或旗幟與設定檔不一致</b></summary>
<br />

**設定 › 中國大陸特色功能** 會依中國大陸的規範調整介面中部分地區的名稱與旗幟。安裝時，Windows 的國家或地區為中國大陸的，預設啟用旗幟替換與文字補全，其他地區預設不啟用。該功能僅作用於介面顯示，不修改設定檔、日誌、搜尋、複製內容與匯出資料，可在同一處變更。
</details>

<details>
<summary><b>程式中填寫的 127.0.0.1:10000 無法連線</b></summary>
<br />

先看系統匣圖示。紫色表示透明代理正在執行，此時本機混合連接埠不監聽，把程式改回直接連線即可。灰色表示未啟用或待命，先在主控確認核心是否執行。綠色時仍無法連線，核對 **設定 › 代理** 中的連接埠是否更動過。
</details>

<details>
<summary><b>延遲正常，網頁卻打不開</b></summary>
<br />

延遲測試只確認能否連線到節點伺服器，不經過代理存取網站。節點本身可達，而帳號到期、流量用完或出口受限時，就會出現這種情況。用主控上的「連線測試」逐站確認，再換一個節點對照。
</details>

<details>
<summary><b>區域網路內的其他裝置無法使用這個代理</b></summary>
<br />

這是刻意的限制。Clash# 固定監聽 `127.0.0.1`，設定檔中的 `allow-lan` 不生效。需要為多臺裝置提供代理時，應在路由器等裝置上部署。
</details>

<details>
<summary><b>備份與更新</b></summary>
<br />

**設定 › 資料** 可將 Clash# 設定匯出為單個檔案（可選包含代理設定與訂閱），供日後匯入。日誌可單獨匯出為 SQLite 資料庫，不支援匯入日誌。

**關於** 頁顯示應用程式版本、組建與核心版本，並在 GitHub Releases 檢查穩定版。更新時請下載並執行新版安裝程式。
</details>

深入了解接管方式與復原過程，請參閱 [接管模式與網路復原](./network.md)。

深入了解訂閱更新與失敗原因，請參閱 [訂閱、設定檔與節點](./subscriptions.md)。

深入了解安裝、修復與解除安裝，請參閱 [安裝、更新與解除安裝](./installer.md)。

仍未解決時，可在 [GitHub Issues](https://github.com/Water-Run/ClashSharp/issues) 回報。附上介面顯示的支援代碼，不要附上訂閱連結與權杖。

---

[備份、記錄與統計](./data.md) · [使用指南](./README.md) · [從原始碼構建](./build.md)

<div align="center" dir="ltr">

[English](../en/faq.md) · [简体中文](../zh-Hans/faq.md) · **繁體中文** · [한국어](../ko/faq.md) · [Русский](../ru/faq.md) · [فارسی](../fa/faq.md)

</div>
