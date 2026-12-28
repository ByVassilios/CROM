# CROM / Chat Relay Of Mortals

**CROM (Chat Relay Of Mortals)** is a lightweight background application that captures chat messages sent through **ToT!Chat** and forwards them to your chosen **Discord channels** via webhooks.

[![CROM GUI](https://i.postimg.cc/Bbf0W9F0/2026-03-16-13-10-17.png)](https://postimg.cc/VrgTMh4G)

---

## Features

- Relay **Conan** chat messages directly to Discord
- Support for **multiple Discord webhooks**
- Set **custom embed colours** per user, or use random colours
- Route specific users to **custom Discord channels**
- Built-in **message queue** to help stay within Discord rate limits
- Option to **launch automatically on Windows startup** from the taskbar icon

---

## Installation

1. Download the appropriate `.zip` file from the [Releases page](https://github.com/ByVassilios/CROM/releases)
2. Extract the archive to any folder of your choice
3. Run `CROM.exe`

---

## Setup Guide

### 1. Launch CROM

Start the application by running:

```bash
CROM.exe
```

Once launched, find the **CROM icon** in your Windows taskbar tray and click it to open the GUI.

---

### 2. Enable Webhook in Conan

#### Original version

In **Conan**, navigate to:

`Sudo Player Panel -> Roleplay -> Chat & UI Settings`

Click **Enable Webhook**.

The URL shown below the button will be your **Listener URL**.

[![Webhook Setup](https://i.postimg.cc/6pn8p5PC/2026-03-16-18-36-34.png)](https://postimg.cc/k2MJj9q5)

#### Enhanced version

In **ToT!Chat V2**, open `Chat Settings -> Webhook`, then:

1. Tick **Enabled**
2. Set **Type** to `Raw` and **Verb** to `Post`
3. Leave **Body** as it is
4. Make sure **URL** is the same as the **Listener URL** in CROM, for example `http://localhost:6969/message/`
5. Close the game and open `ConanSandbox/Saved/Config/Windows/ModHttp.ini` in the Conan Exiles install folder. Create the file if it does not exist
6. Add the lines below, using the same address and port as your **Listener URL**, then start the game again:

```ini
[TotChat]
AllowedOrigin="http://localhost:6969"
```

Without steps 5 and 6 the game blocks the messages and CROM never receives them.

---

### 3. Create a Discord Webhook

In your target Discord channel:

1. Right-click the channel
2. Click **Edit Channel**
3. Go to **Integrations**
4. Click **Create Webhook**
5. Select the webhook you want to use
6. Click **Copy Webhook URL**

Paste this URL into the **Discord Webhooks** section inside CROM.

---

### 4. Save and Start Relaying

Click **Save Changes** in CROM.

You're done - chat messages should now begin relaying from Conan to Discord.

---

## Notes

- CROM runs quietly in the background
- You can reopen the interface anytime from the **taskbar tray icon**
- Startup behavior can be configured by **right-clicking the tray icon**

---

## Bug Reports / Support

If you run into any issues, contact me on Discord:

**`vassilios`**
