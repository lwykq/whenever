<p align="center">
  <img src="pictures/icon.png" width="110" alt="Whenever, a yellow square with a black comma">
</p>

<h1 align="center">Whenever</h1>

<p align="center">Type one sentence and your PC does it from then on.<br>by lwykq</p>

<p align="center">
  <a href="https://github.com/lwykq/whenever/releases/latest/download/Whenever-Setup.exe"><b>Download for Windows</b></a>
</p>

<p align="center"><a href="https://t.me/lwykqs">Telegram</a> · <a href="https://www.youtube.com/@lwykq">YouTube</a></p>

![Three rules in Whenever](pictures/rules.png)

You write something like this:

> whenever I open Minecraft, mute Discord

Whenever shows you how it understood that. You click **Turn it on**, and that's a rule. It runs until you switch it off.

It's free, there's no account, and it works without internet. If you like it, give it a star at the top of this page. That helps other people find it.

## Some rules to steal

Copy one, paste it into Whenever and change what you want.

- While any game is open, mute Discord and black out the other screens.
- Whenever a zip lands in Downloads, unpack it and move it to the Recycle Bin.
- Whenever my headphones disconnect, pause the music.
- Whenever it's 01:00 while any game is open, say "Go to bed" out loud.
- While Blender is open, keep the PC awake.
- Every 45 minutes, show "Stand up and drink some water".
- While it's between 20:00 and 07:00, switch to dark mode.
- Whenever I press Ctrl+Alt+M, mute the PC.

**Whenever** does something once. **While** does it and puts it back when it's over, so Discord is loud again after your game.

A rule is only text, so you can send one to a friend. **Copy** is under every rule. If you made a good one, [post it here](https://github.com/lwykq/whenever/issues).

## What it knows

| It can notice | It can do |
|---|---|
| an app or any game opens, closes, or has been open for a while | mute an app or the PC, or set the volume |
| a time, or every few minutes | pause, play or skip your music |
| a file lands in a folder | unpack a zip, move a file, open it, or put it in the Recycle Bin |
| headphones or speakers connect or disconnect | black out your other screens |
| a USB drive is plugged in | switch between dark and light mode |
| you're away, you lock or unlock the PC, you log in | open an app or a website, or close an app |
| the battery gets low, or the charger goes in or out | show a message or say it out loud |
| you connect to a certain Wi-Fi | keep the PC awake, lock it or put it to sleep |
| you press a shortcut | wait a bit between two things |

You can add "on weekdays", "between 22:00 and 06:00" or "while Spotify is open" to most rules.

It only understands English. If it doesn't get your sentence, it says so and doesn't guess. You can also click **Pick from lists** and put the rule together with menus.

![A sentence, and how Whenever understood it](pictures/typed.png)

## Install

You need Windows 10 or 11.

1. [Download Whenever-Setup.exe](https://github.com/lwykq/whenever/releases/latest/download/Whenever-Setup.exe) and open it. You'll probably see [a blue warning](#the-blue-warning). Click **More info** and then **Run anyway**.
2. Click through the setup.
3. Whenever opens. After that it's the yellow icon next to the clock.

If you don't want to install anything, [download Whenever.exe](https://github.com/lwykq/whenever/releases/latest/download/Whenever.exe) and double-click it. It's one file, smaller than most photos.

Rules only work while it's running, so turn on **Start with Windows** in the settings.

### The blue warning

![Windows protected your PC](pictures/warning.jpg)

It doesn't mean Windows found a virus. It means Windows doesn't know who made this, and small projects get that a lot. Only click **Run anyway** if you got the file from this page.

If Windows says it found a **virus** or a **threat**, that's something else. Don't start it, delete the file and [tell me](https://github.com/lwykq/whenever/issues).

If it says **Smart App Control** blocked it, it can't run on your PC yet. Don't turn that off just for this.

## Is it safe?

- It can't run commands, and it can't shut down or restart your PC. I left that out on purpose, so a rule from somebody else can't do much harm. Still read a rule before you turn it on.
- It never deletes a file for good. Files only go to the Recycle Bin, and when it moves one, it doesn't replace another one.
- It doesn't open programs that came from the internet, even if a rule says so. Installed apps are fine.
- It needs no admin rights.
- It sends nothing anywhere, except when you click [Ask Claude](#ask-claude).
- **History** shows what it did and when, and what went wrong.
- All the code is on this page, and GitHub builds the downloads from it. Microsoft Defender found nothing. Check it yourself: right-click the file and pick **Scan with Microsoft Defender**.

Closing an app is like clicking its X. Most apps ask you to save first, but not all of them do, so be careful with rules that close things.

### Check a download

With the [GitHub CLI](https://cli.github.com) you can see that GitHub made your file from this code:

```
gh attestation verify Whenever-Setup.exe --repo lwykq/whenever
```

That proves where the file comes from. It doesn't prove that the code has no mistakes.

## Ask Claude

You don't need this. Whenever reads your sentences by itself, without any AI.

For sentences it doesn't get, you can put in your own API key from Anthropic. Then there's an **Ask Claude** button. It sends that one sentence to Claude, and Claude rewrites it into words Whenever knows. You still see the rule before it goes on, and after that it runs without Claude.

Anthropic charges you for it, usually around a cent each time. Your key is locked with your Windows login. Whenever isn't made by or connected to Anthropic.

## Good to know

- A game is anything that fills the whole screen, except browsers and video players. If it misses yours, use the name of the game in the rule.
- Black screens are only black windows on top. Click one and it's gone.
- It can't see which website is open, only which app.
- Zips with a password stay how they are.
- If it crashes or the power goes out, it puts things back the next time it starts.

## What isn't tested yet

I tried it on Windows 11, and there are automatic tests for the rest. These things need a real person, real hardware or a real account, so they could still have mistakes:

- Windows 10
- laptops: battery and charger
- real Bluetooth headphones
- putting the PC to sleep
- Ask Claude with a real key

If something breaks, open an [issue](https://github.com/lwykq/whenever/issues) and write the rule and what happened.

## Removing it

Remove it in the Windows settings under **Apps**. It asks if your rules should go too. If you only have the one file, turn off **Start with Windows**, quit it and delete the file. Your rules are in `%APPDATA%\Whenever`.

## Build it yourself

You don't have to install anything for that, the compiler is already in Windows. Download the code and double-click `build.cmd`. Then it's in the `out` folder. `build.cmd test` also runs the tests.

## More from me

- [Maximus](https://github.com/lwykq/maximus), a penguin that sits on your screen and does stuff on your PC
- [Culprit](https://github.com/lwykq/culprit), your PC lags, you press a key, and it tells you who did it
- [Squadfall](https://github.com/lwykq/squadfall), a lobby with your friends for Minecraft

## Rights

Free to download and use, also at school or work, and you can change your own copy. Please don't upload it somewhere else or sell it. The details are in [LICENSE](LICENSE).
