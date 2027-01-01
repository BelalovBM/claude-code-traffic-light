# Changelog

## 0.9.18 (beta)

**Fixed**
- **The estimate of the limits stood still with a new model (Opus 5.6).** The weight of a model is learnt from the exact figures, and the first one with a little of a new model could make it count for a fifth of what it does: the estimate hardly rose, and the background `/usage`, which waits for that rise, did not run. A new model now stays close to its family until its own figures say enough, and **Refine the limits by itself** keeps asking while a model with few figures adds a percentage point or more.
- **The Prices page opened from the statistics had a scroll bar for the whole window**: the list of models took more height than the window left it. Only the list scrolls now, whichever way the page is opened.
- **A new version of a model was priced as the older one its name begins with** (Opus 5.6 as Opus 5, $5/$25 instead of $4/$20) unless the prices had been loaded from LiteLLM, and the older one went missing from the list of prices. Only a dated name counts as the same model now.
- The program's own background `/usage` could show up in the menu as a session for a few seconds.

**Changed**
- Built-in prices of Opus 5.6, Sonnet 5.6, Fable 5.2 and Mythos 5.2; all of them checked against Anthropic's price list on 30.12.2026.

## 0.9.17 (beta)

**Changed**
- **A request too long to be seen in full can no longer be allowed where it is cut.** The panel shows a request as it is, with its line breaks and spaces, and a long one scrolls; until now it was cut at 700 characters (300 in a push) with the spaces run together, and **Allow** stayed, so the end of a long command could go unseen. A request over 20,000 characters can only be denied in the panel, and one over 1,200 characters comes to the phone with **Deny** only; both can still be allowed in the session window. A forged "allow" for such a request is refused.
- **A session that waits for you comes first in the tray menu**, above the limits, with what answers it in one click: the request in the panel, or the session's window.
- **The prices have a page of their own** in the settings (**Prices**), with all the models the program knows: those of your transcripts of the last 30 days first, then the others, in a list that scrolls under its headings (until now only the models used were listed); the Claude Code page keeps the connection, where things are kept and removing everything, and the settings window is a little lower.
- **The Claude Code page shows the last event from the hooks** ("Last event from the hooks: at 14:32"): connected is not yet proof that the events arrive.
- **The statistics mark the days with no data at all** with a dashed axis (before the first day in Claude Code's transcripts), so they are not read as days without use, and the total of 7 days is a share of the weekly limit: "≈ 2.4 weeks of the limit" read as more than a limit spent. For 30 days it says "≈ 2.4 weekly limits in 30 days".
- **The welcome window:** **Start** and **Set up later** (which connects nothing, as it says) instead of Finish and Skip, and the grey lamp of "no active sessions" in the legend, also on the About page.
- In the panel, **Allow and don't ask again** looks secondary to the one-time answers.

**Fixed**
- **Deny** in the panel on the computer told Claude Code "Denied from the phone". The reason now says that the user denied it, and where: on the computer or from the phone (Claude took the old short text for a rule of the hook).
- Texts that promised more than the program knows: the Phone page said "notifications go to your phone" when the ntfy server had only accepted the test (now it says that, and asks for a test until one is sent); the update check said "the program installs nothing", although **Update** does when pressed; the hint to see the limits did not say what it was for; "How to use" spoke of "this page" for the Permission prompts page.
- On the Permission prompts page the time limit for an answer stayed editable with both ways of answering off.
- `--selfcheck` with the program running took the running program's pipes and single-instance mutex, sent it the command to open its settings and quit without pictures.

## 0.9.16 (beta)

**New**
- **Update from the menu**: a newer version gets **Update** in its notice, at the top of the menu and on the About page. A copy downloaded from GitHub downloads the new file, checks it against the release's `SHA256SUMS.txt` and swaps itself by renaming: the hooks, autostart and shortcuts keep their path, and sessions may go on running. A copy installed with winget runs `winget upgrade` in a window that says what happens, tries again while a hook of Claude Code holds the file, and starts the program again in any case. Installed by winget for all users, it offers the command to run as administrator. The settings and the history are kept.

**Changed**
- **A copy installed with winget hears of a new version from winget** (`winget show`), not from GitHub: it is told of a version only once winget can install it, days after the releases page.

**Fixed**
- **The limits stayed hidden with Claude Code's non-essential traffic switched off** (`CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC`): Claude Code then fetches neither the figures of `/usage` nor the plan of the account, and the program took the sign-in for one without a subscription. A subscription is now told by its billing as well, and the program's background `/usage` is allowed that one request, for that run only (the other sessions keep the setting); the Notifications page says so. Under a policy of the organization that forbids it, the program shows no limits rather than an estimate it can never correct, and says why.
- **Opening `/usage` or `/config` turned a session red** ("waiting for you") until its next action: Claude Code marks a session as waiting while a window of its own is open. Such a window no longer counts, and a wait learnt from Claude Code's list of sessions ends when the list says the session no longer waits.
- After signing in to Claude Code with another account, the window of the limits was counted from the figures of the old one.
- Without exact figures, the menu also points to refining the limits by itself, and with the non-essential traffic switched off the Notifications page says that your own `/usage` gets no figures. The variable is also found where VS Code passes it to the Claude Code of its extension (`claudeCode.environmentVariables`): `/usage` in the extension then shows the figures but saves none.

## 0.9.15 (beta)

**Fixed**
- **Claude Code's folder moved with `CLAUDE_CONFIG_DIR` is followed**: the hooks, the sessions, the transcripts and the figures of the limits are taken from there, also when the variable is set after the program started; the settings page names the real file. Until now the program kept to `~/.claude`, said it was connected and stayed silent.

## 0.9.14 (beta)

**Changed**
- The project page has the traffic light as its icon, in the browser's tab and for the sites that list the program from winget.

## 0.9.13 (beta)

**Changed**
- **The tray menu opens in the same place every time**, against the icon on the side away from the taskbar, for the left and the right button alike; Windows put it wherever the mouse was, so it moved from one opening to the next.
- **The chart of the 5-hour windows leaves out the days without one**, so the windows stand close; a double line marks where days are left out, and twenty days with work fit at a time.

## 0.9.12 (beta)

**New**
- **winget:** `winget install BelalovBM.ClaudeCodeTrafficLight`, and the program starts without the SmartScreen warning. A new version reaches winget a few days after the releases page.

**Fixed**
- Started through a link (winget makes one for the program where Windows lets it), the program now works from its own folder: the settings and the figures stay there, and the hooks and autostart point at the program itself, not at the link.
- Times in the menu and the panels are written with a colon, 20:44, whatever the regional format of Windows (one with a dot made it 20.44), and the logs keep the usual calendar under a Thai, Arabic or Persian format.
- The background `/usage` counted only an answer in English: one in another wording or language would have looked like a failure, with the notice "Could not refine the limits", though Claude Code had saved the figures. A run now counts by the figures Claude Code saved.

## 0.9.11 (beta)

**New**
- **The history of the limits**, on a tab of its own in the statistics window, **Limits**: where the current week stands and where its pace leads by the reset; a bar per week with its peak, and a click on one shows how that week filled up, when it ran out and when Anthropic reset it early; the 5-hour windows on a line of time, each as high as its peak, red where it ran out, with how long it was then until the reset, and for the days in sight the average peak and the hours of the day with the most use. Both charts scroll sideways. The points are the exact figures of `/usage` the program keeps, the rest is estimated from the transcripts (≈). Finished windows and weeks are kept in `limit-history.json` for good, after Claude Code has deleted the transcripts they came from.

**Fixed**
- A finished session could turn red with "stopped by an error", and the phone be told, an hour after its turn: Claude Code prepares a compaction in the background and, when that request to Anthropic fails (an overloaded server), reports it as an error, though nothing was running. Such an error now leaves the session as it was.
- A question Claude Code asks that the program does not answer itself (several questions at once, or several answers to tick) brought up a panel with the question again and the wrong reason, "the program was not running". Such a question now turns the session red at once with the usual notice, and is answered in the session's window.

## 0.9.10 (beta)

**Changed**
- **A click on a notification now only closes it**, so a notice in the way can be taken away without being sent to another window. Going back to the session is on a button of its own, **Open the session window**; the notices with something to do have one too (**Answer**, **Open the settings**, **Open the download page**). Where Windows notifications are not available the balloon has no buttons, and a click on it does what the button would.

**Fixed**
- Closing the notice about an API error with its cross now counts as a reaction, as the setting says, and the phone is not told. The same for "Claude Code needs you" when there is nothing to answer from the program.
- A notice no longer takes the place of another on the screen or makes it go too soon.
- When the session has no window to bring forward, a notice says so instead of nothing happening.
- **Answer** on a notification no longer opens the panel of a request answered in the meantime.
- **Show window**, and a click on a notification, could bring up the wrong window: any program with the name of the session's folder in its title would do, such as Explorer open on that folder or a browser tab. Now only the editor the session runs in is searched, all its windows rather than the first (a second VS Code window could not be found before), and the folder above counts when the session moved into a subfolder.
- The settings opened from a notification no longer stay behind the other windows.

## 0.9.9 (beta)

**New**
- **Use at API prices.** A block of its own under the limits shows the tokens Claude Code used today and in the last 30 days, and what they would cost at Anthropic's API prices: on a subscription, to see what the same work would cost by the token; with a sign-in by API key, which has no limits to show, close to the bill. Every kind of token at its own price (input, writing the cache for 5 minutes or an hour, reading it, the reply with its thinking), web searches and fast mode too. **Settings → Claude Code → Use at API prices** switches it off.
- **Statistics.** **Statistics…** in the tray menu opens a window with the use of today, 7 or 30 days: the total (on a subscription in the share of the weekly limit, with the dollars at API prices next to it), what it went on (reading the cache, writing it, the replies), what made it dearer (a context over 600k tokens, breaks longer than the cache lasts, each with what helps; the compactions), the sessions and the days.
- **Prices of the models in the settings**, with where each came from (the program, LiteLLM, you). **Update prices from LiteLLM** loads them from the open price file of LiteLLM on GitHub (one anonymous request), and once a day if that is switched on (off by default); the card says when they were last loaded, the menu and the statistics how current the prices are. LiteLLM goes first: a price typed in stays only for a model LiteLLM does not have. A price missing from the file keeps the known one, and one more than five times off is left out.

**Fixed**
- How full the context is could show 100% at half the real size. Newer Claude Code prepares a compaction in the background and notes the size at which it started; that size was taken for the point where Claude Code compacts. Only compactions made at that point count now, and the limits learnt before are learnt again from the transcripts.
- A "finished" notice right after a prompt, when Claude Code put to use a compaction it had prepared in the background: the restart of the session that follows a compaction was taken for the end of the turn.
- Reading the cache on Sonnet 5.5 is priced at $0.10 per million tokens (it was counted at $0.20).
- The settings page stayed empty when the statistics window had been opened first.
- Moved to a monitor with a larger scale, the settings window could reach below the taskbar: windows now fit the working area of the monitor they are on. The scroll bars of the settings and the statistics are dark in the dark theme.
- The settings window grew back after being made smaller by hand: a size set by hand is now kept, and the page scrolls.
- An indented check box in the settings could cut off its last line (in English, "Refine the limits by itself …").

## 0.9.8 (beta)

**Fixed**
- An idle session could show "compacting" for twenty minutes without compacting anything. Newer Claude Code prepares a compaction in the background and sends the same "compaction starts" event for it, but no "compaction done" until the summary is used. An automatic compaction announced while a session is idle is now taken for that preparation, and the session stays as it was; `/compact` and a compaction within a turn show as before.
- The background `/usage` took an answer without the 5-hour line (Claude Code leaves it out when Anthropic reports no 5-hour figure) for a failure, and three such answers in a row brought the notice "Could not refine the limits". The weekly figure alone now counts, an answer with no figures at all (Claude Code worked, Anthropic sent none this time) is tried again later and told only if it lasts six times in a row, and the whole answer goes to the log.

## 0.9.7 (beta)

**New**
- **Refine the limits by itself** (Settings → Notifications → Claude usage limits, off by default): the app runs Claude Code's own `/usage` hidden whenever the estimate may be more than 1% off (a rise of 10 percentage points, 2 from 90% on; a model without figures; an exact figure an hour old, a quarter of an hour from 90% on), so the limits in the menu stay close to exact. The threshold comes down by itself when the estimate starts to miss (a model, an effort or a size of context it was not learnt on) and goes back up as it gets right. A brake keeps it rare whatever happens: at least 5 minutes between runs, longer after failures, kept across restarts; a last limit of 300 a day, above what the brake lets through, with a notice if it is ever reached. It asks no model, uses no limit, is not saved as a session and runs no hooks; Claude Code asks Anthropic with its own sign-in. Claude Code is found by itself or chosen by hand. If it fails three times in a row, one notice says why.
- **One switch for the limits.** **Watch Claude's usage limits** turns all of it on or off; the push line, the notices and the background `/usage` are under it. "Ran out", "back" and "a new window" are one choice now. A sign-in without a subscription (an API key) has no such limits, and the app shows none.
- A notice when a used 5-hour or weekly window ends and a new one begins.
- Waiting notices say what Claude Code asks in the program's language: "Claude asks a question" with the question itself, instead of "Claude needs your permission to use AskUserQuestion".
- In the panel near the tray, "Also sent to the phone" stands out in bold and colour.

**Fixed**
- The usage limits after an early reset by Anthropic (the use dropped while the reset time stayed): the use before the reset no longer counts in the new window, which made the weekly estimate fall behind.
- A model used less than the main one (Sonnet next to Opus) kept nearly the main one's weight; it now gets its own from its figures, and the 5-hour estimate no longer runs ahead.
- After `/compact` the session's menu entry kept the context size from before the compaction until the next reply.
- The clock lamp could stay on for a session that had published a page on claude.ai: Claude Code lists its watch on that page as a background task that never ends. Tasks Claude Code itself lists as finished no longer count either.
- A stray frame line across the panel near the tray when it grew, and across a settings card when its **More** opened.
- In the settings, the labels of number fields wrapped onto two lines; they now take the row up to the field, which stands at the right. A page could get a horizontal scroll bar when its **More** opened; pages now scroll only up and down.
- The usage figures of the background `/usage` that repeat the last ones replace them instead of piling up, so the history the estimate learns from is not pushed out.

## 0.9.6 (beta)

**New**
- **New versions:** **Settings → General → Look for new versions** (off by default) looks once a day with one anonymous request to GitHub; a newer version gets an entry at the top of the tray menu and one notice. **About → Check for new versions** looks once, whether or not that is on. Nothing is downloaded or installed by itself.

**Fixed**
- The **About** page could need a scroll bar; the settings window now leaves room below the last card, and grows when a page still does not fit and the screen allows it.

## 0.9.5 (beta)

**Changed**
- Every panel near the tray, for a question as well as for a permission prompt, has **Open the session window** in the same place above **Later**.

## 0.9.4 (beta)

**Fixed**
- In the panel with a permission prompt, Allow and Deny touched each other and ended short of the full-width button below; they now have a gap and line up with it.

## 0.9.3 (beta)

**New**
- The panel with a permission prompt has **Open the session window**, to look at what led to the request before answering (a question already had it).

**Fixed**
- A background task that Claude stopped itself (TaskStop) kept the session on the clock lamp for half an hour after the work was done. Such a task now counts as ended, and where Claude Code reports its background tasks itself, that list is used.

## 0.9.2 (beta)

**New**
- **Usage limits.** How much of Claude's 5-hour and weekly limits is used, with the reset times: at the top of the tray menu, on the second line of the icon tooltip and at the end of every push. The exact figures are the ones Claude Code saves when you run `/usage`; in between, the use since is estimated from the session transcripts (marked `≈`), with each model weighed by what your own `/usage` figures on your plan showed (nothing about the size of the limits is built in). Optional notices, here and on the phone, every N percent, when a limit runs out and when it is back (**Settings → Notifications → Claude usage limits**). The program never contacts Anthropic and never touches your Claude sign-in.
- **Waiting for a background task has its own lamp:** yellow with clock hands, so it is clear without the menu that Claude is not thinking but waiting for a build or tests, and goes on by itself. If that wait lasts 30 minutes (changeable, or off), one notice comes here and on the phone: a stuck task or a server left running no longer looks like work for ever.
- **Errors are no longer "finished".** A turn ended by an API error (a usage limit, overloaded servers, a lost sign-in) turns the session red with "stopped by an error", and a notice here and on the phone says what happened, with Claude's own words. This uses a new hook event: after updating, open **Settings → Claude Code** and click **Connect / repair** once (the program reminds you at start).
- **The context of each session:** how full it is, in the session's menu entry, and one warning on this computer at 90% of the point where Claude compacts it on its own (learnt per model from Claude Code's own compactions).
- **"Done" says what was done:** the first line of Claude's last message, in the notice here and, when chat details may be sent, on the phone.

**Fixed**
- A background task that ran longer than 30 minutes (a long benchmark or build) was reported as finished while it was still running. The session now stays in the waiting state for as long as the task's process runs.

## 0.9.1 (beta)

**New**
- **Allow and don't ask again.** When Claude Code offers a rule so it does not ask again (its own second answer, such as "Yes, allow npm test for this project"), the panel near the tray has that answer too, with the rule shown under it, and the phone gets a third button, **Always**. The rule is exactly the one Claude Code offered; nothing else is added.

**Fixed**
- After a permission prompt was answered, the light stayed red until the command finished: a long build or test run looked like a session waiting for you, and a "waiting" push could follow a minute later. The session is now yellow again right after the answer: from the panel, the phone, or the Claude Code window itself.

## 0.9.0 (beta)

The first public version. A beta: everything described works and was tested, but not yet on many different computers.

**What it does**
- A tray traffic light for every Claude Code session, in the console and in VS Code: yellow working, blue compacting, red waiting for you, green done.
- A tray menu with all sessions, named after the chat title: bring a session's window to the front, mute one session, pause everything on this computer for an hour, the rest of the day or until resumed.
- Windows notifications when Claude waits for you or finishes; the "waiting" one has an **Answer** button.
- Permission prompts and questions with answer options can be answered without the Claude Code window: from a panel near the tray, from the keyboard (Win+Alt+C), or from the phone (experimental, off by default).
- Pushes to the phone through ntfy (ntfy.sh or your own server), only when you are probably away: no reaction on the computer, or a locked screen. A turn that only waits for Claude's own background task (a build, tests) is not reported as finished.

**The program**
- One portable .exe: no installer, no administrator rights, no telemetry.
- 7 languages; light, dark and system theme; Windows high contrast; sharp on monitors with different display scales.
- `--selfcheck` photographs every window and writes a report, to check the look on a computer without Claude Code.

**Download**
`ClaudeCodeTrafficLight.exe` below; check it against `SHA256SUMS.txt`. The file is built by GitHub Actions from this tag and is byte-identical to the author's local build. It is not signed yet, so Windows SmartScreen may warn: **More info → Run anyway**.
