[Clash#](../../../README.md) · [User guide](./README.md)

# Triggers

A trigger runs an ordered list of actions once all of its conditions hold. Conditions cover entering the app, starting the proxy, notifications of a chosen level, traffic in a time window, traffic of the current run, rate, active connections, runtime and system time. Actions include switching the mode, closing connections, turning transparent proxy, connection sampling or launch at sign-in on or off, sending a notification and exiting. Each trigger shows when it last fired.

To get a reminder when traffic reaches a limit, select session traffic as the condition, set a threshold and add a notification action. With that action alone, the current proxy mode stays unchanged.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/trigger.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/trigger.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/trigger.night.webp"><img src="../../assets/guide/en/trigger.day.webp" width="100%" alt="Choosing a trigger condition"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/triggers.night.webp"><img src="../../assets/screenshots/en/triggers.png" width="100%" alt="Triggers"></picture>
</p>

## How conditions are evaluated

All conditions in a trigger must hold at the same time. Entering the app, starting the proxy and notifications are evaluated as they happen. The other conditions are checked about every 30 seconds, so a rate peak that lasts only a few seconds may fall between two checks.

| Condition | Fires when | Can fire again |
| :--- | :--- | :--- |
| **When entering the app**, **When proxy starts**, **When a notification level appears** | The event happens | The next time it happens |
| **Upload rate**, **Download rate**, **Active connections**, **Traffic in a time window** | The threshold is reached | After falling below the threshold and reaching it again |
| **Session traffic**, **Runtime** | The threshold is reached | After Clash# is restarted |
| **Total traffic used** | The total reaches the threshold | After the trigger is edited |
| **System time** | The set time has passed | The next day |

If a rate stays above its threshold, the trigger fires once and does not remind you every 30 seconds. System time asks whether the set time has already passed today. If it is set to 09:00 and you open Clash# at 10:00, the trigger still fires.

> [!NOTE]
> An event holds only at the moment it happens. If you put **When entering the app** and **When proxy starts** in one trigger, they never hold at the same time, and the trigger never runs. Use two triggers instead.

## How actions run

Actions run strictly in list order. **Exit application** can only be the last one, since nothing after it would get a chance to run. When several triggers match at once, they are handled from top to bottom, and the upper one wins if their actions conflict.

Switching the mode or transparent proxy affects networking on the entire computer. It is worth starting with only a **Send notification** action, checking that it fires when you expect, and then adding the real action.

## Some combinations

| Goal | Condition | Actions |
| :--- | :--- | :--- |
| Stop the proxy at night | System time 23:30 | Switch proxy mode to Disabled |
| Avoid using too much data | Traffic in a time window reaches a threshold | Send notification, then switch proxy mode to Standby |
| Clear old connections after starting | When proxy starts | Disconnect connections |

If a trigger does not behave as expected, open **Trigger logs** first. They record when it fired and the result of each action. Then check the main switch under **Settings › Triggers**.

To learn more about notification levels, see [Notifications and the system tray](./desktop.md).

To learn more about where traffic statistics come from, see [Backups, logs and statistics](./data.md).

---

[Agents with your consent (MCP)](./agent.md) · [User guide](./README.md) · [Mainland China features](./regions.md)

<div align="center" dir="ltr">

**English** · [简体中文](../zh-Hans/triggers.md) · [繁體中文](../zh-Hant/triggers.md) · [한국어](../ko/triggers.md) · [Русский](../ru/triggers.md) · [فارسی](../fa/triggers.md)

</div>
