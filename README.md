<p align="center">
  <img src="docs/assets/readme-hero.svg" alt="MarkDowner — Your Markdown. Beautifully in focus." width="1120">
</p>

<p align="center">
  <strong>A quieter place to read, write, and connect your thoughts.</strong><br>
  A native Windows Markdown reader and editor, built with C# and WinUI 3.
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Windows-Native-38BDF8?style=flat-square&amp;logo=windows&amp;logoColor=white" alt="Native Windows app">
  <img src="https://img.shields.io/badge/WinUI-3-A78BFA?style=flat-square" alt="WinUI 3">
  <img src="https://img.shields.io/badge/.NET-10-818CF8?style=flat-square&amp;logo=dotnet&amp;logoColor=white" alt=".NET 10">
  <img src="https://img.shields.io/badge/Files-Local-34D399?style=flat-square" alt="Local files">
</p>

<p align="center">
  <a href="#-a-workspace-that-stays-out-of-your-way">Features</a> ·
  <a href="#-get-started">Get started</a> ·
  <a href="#-make-yourself-at-home">Using MarkDowner</a> ·
  <a href="#-built-for-your-files">Document handling</a> ·
  <a href="#-under-the-hood">Development</a>
</p>

---

## ✨ A workspace that stays out of your way

Open a folder. Find your notes. Start reading.

MarkDowner turns a folder of `.md` and `.markdown` files into a focused workspace:
a nested explorer on the left, your document in the middle, and a navigable
outline on the right. Reading is the default. Editing is one click away.

<table>
  <tr>
    <td width="50%" valign="top">
      <h3>📂 One folder, every note</h3>
      Browse subfolders in a recursive tree, filter filenames, and collapse the
      explorer when you want more room.
    </td>
    <td width="50%" valign="top">
      <h3>📖 Read beautifully</h3>
      Enjoy rendered Markdown with tables, task lists, emphasis, links, and
      fenced code, with optional colour schemes for the rendered Markdown.
    </td>
  </tr>
  <tr>
    <td valign="top">
      <h3>✍️ Write without the friction</h3>
      Switch to source editing and use the toolbar for headings, bold, italic,
      strikethrough, links, lists, quotes, and code blocks.
    </td>
    <td valign="top">
      <h3>🧭 Find your place</h3>
      Jump between headings with <strong>On this page</strong>. In edit mode,
      selecting a heading moves the caret to its source line.
    </td>
  </tr>
  <tr>
    <td valign="top">
      <h3>💾 Keep your files yours</h3>
      Work with ordinary files on disk. Save to the original document, preserve
      its encoding and line endings, and get warned about external changes.
    </td>
    <td valign="top">
      <h3>🎨 Native by design</h3>
      Fluent controls, a theme-aware app icon, and app-level commands in the
      title bar keep document actions with the document.
    </td>
  </tr>
</table>

## 🚀 Get started

### Run a release

Download the Windows x64 `.zip` from [Releases](https://github.com/woanware/MarkDowner/releases),
extract the **entire ZIP** to a folder, and run `MarkDowner.exe`. Keep the other
files and folders alongside the executable.

Portable releases include .NET and Windows App SDK. No installation,
administrator rights, signing certificate, or Developer Mode is required.
The Microsoft Edge WebView2 Runtime is still required. Windows may warn about
unsigned downloads; verify the source and the supplied SHA-256 checksum.

### What you need to build from source

| Requirement | Details |
| --- | --- |
| **Windows** | Windows 10 version 1809 or later |
| **.NET SDK** | .NET 10 |
| **WinApp CLI** | Version 0.8 or later |
| **WebView2** | Microsoft Edge WebView2 Runtime |
| **Developer Mode** | Enabled for development package registration |

### Launch the app

From the workspace root:

```powershell
winapp run .\MarkDowner\MarkDowner.csproj --arch x64 -p Platform=x64 --detach --devtools off
```

The first run restores NuGet dependencies. A normal development build needs
neither Visual Studio nor a cloud service.

> [!IMPORTANT]
> Development launches stay **packaged** and use WinApp. Portable release ZIPs
> are explicitly **unpackaged** and run directly through `MarkDowner.exe`.

Choose **Open folder** in the title bar to browse a folder, or drag one or more
`.md` or `.markdown` files from File Explorer onto the app.

## 🪄 Make yourself at home

| Action | How it works |
| --- | --- |
| **Open a workspace** | Use **Open folder** or **Ctrl+O**. Markdown files appear recursively without changing your folder structure. |
| **Open dropped files** | Drop a single note to read it immediately. Drop several to open the first and list them all in the explorer, even if they come from different folders. A new drop replaces the list, not the files on disk. |
| **Find a note** | Filter filenames in the explorer. Refresh after adding, removing, or renaming files outside the app. |
| **Read or edit** | Use **Edit** or **Ctrl+E** to toggle modes, including when the rendered reader has focus. Formatting tools wrap selected text or insert a placeholder at the caret. |
| **Save your work** | Use **Save** or **Ctrl+S**. An asterisk marks unsaved changes. |
| **Export a PDF** | Choose **Export → PDF (.pdf)** for a paginated copy with your Markdown colours on white pages. |
| **Export a Word document** | Choose **Export → Word (.docx)** for editable headings, paragraphs, lists, tables and links. Local PNG, JPEG and GIF images are embedded; other image references use their alt text. Word and a Microsoft account are not required. |
| **Export standalone HTML** | Choose **Export → Standalone HTML (.html)** for one file you can share or open offline in a browser. It keeps your Markdown colours, adds a clickable table of contents when the note has headings, and embeds local PNG, JPEG, GIF, WebP and SVG images. Remote images are not fetched. |
| **Jump to a section** | Select a heading in **On this page**. Use the contents button to show or hide the outline. |
| **Make more space** | Hide the explorer with the folder-navigation button. |
| **Position the reading page** | Toggle **Left-align reading page** in the document header. On places the page against the left edge; off restores the centred reading column. Your choice is kept as you browse documents during the session. Source editing is always left-aligned. |
| **Colourise Markdown** | Choose **Markdown colours** in the title bar, even before opening a folder. Pick **Graphite**, **Ocean**, **Amber**, **Forest**, **Rose**, or **Iris**; **Classic** restores the original rendering. MarkDowner remembers your choice across folders and app restarts. Only rendered Markdown changes, not your files, editor or app theme. |
| **Change the mood** | Use the title-bar theme button to switch between light and dark. Native controls follow Windows contrast settings. |

> [!TIP]
> **Ctrl+O** opens your workspace, **Ctrl+E** switches modes, and **Ctrl+S** saves.
> Those three shortcuts cover the everyday flow.

Leaving a document, dropping a new set of files, changing folders, or closing
the window with unsaved edits prompts you to **save**, **discard**, or **cancel**.
Dropped notes save to their original paths. Cancelling a drop keeps both your
draft and the current explorer list.

All three export formats work in reading and editing modes. They include your current
edits without saving the original Markdown file. For dropped notes, each note's
own folder is the boundary for relative links and local images; MarkDowner does
not scan a common parent folder.

## 🛡️ Built for your files

### Familiar formats, careful saves

Rendering is powered by **Markdig**. UTF-8 documents, with or without a BOM,
and BOM-marked Unicode files retain their encoding. Original line endings are
preserved when saving.

Before overwriting a file, MarkDowner checks for external modifications and
prepares a replacement. If there is a conflict, your unsaved edits stay open.

### A bounded document viewer

| Supported | Restricted |
| --- | --- |
| Relative Markdown links within the selected root | Paths outside the root and linked/reparse-point entries |
| Local PNG, JPEG, GIF, WebP, and SVG images within the root | Remote images |
| HTTP/HTTPS links, opened in your browser after confirmation | Raw embedded HTML, document scripts, downloads, and browser permissions |

<details>
<summary><strong>Current limits and folder behaviour</strong></summary>

- Rendered HTML is limited to roughly **2 MB** per document.
- Local images are limited to **20 MB** each.
- Folder scanning runs off the UI thread.
- The explorer uses an in-memory tree, not filesystem watching or lazy expansion.
  Refresh it to pick up external file changes.

</details>

## 🧩 Under the hood

| Project | Responsibility |
| --- | --- |
| [`MarkDowner`](MarkDowner) | Packaged WinUI app, native window, document UI, and view model |
| [`MarkDowner.Core`](MarkDowner.Core) | Markdown parsing, formatting, folder scanning, and persistence |
| [`MarkDowner.Tests`](MarkDowner.Tests) | Focused non-UI tests |
| [`scripts`](scripts) | Desktop interaction checks |

### Build and test

```powershell
dotnet build .\MarkDowner\MarkDowner.csproj -p:Platform=x64
dotnet test .\MarkDowner.Tests\MarkDowner.Tests.csproj
```

Source Link is disabled because the SDK's GitHub provider currently rejects
this repository's SHA-256 commit IDs.

### Create a release

The [Release workflow](.github/workflows/release.yml) builds a self-contained
portable Windows x64 ZIP, then creates a **draft** GitHub release with the ZIP,
its SHA-256 checksum, and generated release notes. No signing certificates,
repository secrets, or personal access token are needed; it uses GitHub's
built-in workflow token. It does not publish the release automatically.

For each release, open **Actions > Release > Run workflow**, select **main**,
and enter an increasing version such as `1.0.3` without a `v` prefix. The
corresponding release tag (`v1.0.3` in this example) targets the
commit selected when the workflow starts. Existing tags and releases are never
overwritten. Review the resulting draft under **Releases**, then publish it.

To build the same portable output locally:

```powershell
dotnet publish .\MarkDowner\MarkDowner.csproj --configuration Release --runtime win-x64 --self-contained true `
    -p:Platform=x64 -p:WindowsPackageType=None -p:WindowsAppSDKSelfContained=true -p:PublishTrimmed=false `
    --output .\MarkDowner\bin\portable\win-x64
```

Portable output is intentionally untrimmed to retain the runtime metadata used
by WinUI/WinRT and the Markdown viewer.

### Desktop interaction checks

On an unlocked local desktop, launch a **fresh app instance** with `--json` added
to the WinApp command above. Take the returned `ProcessId` and run:

```powershell
.\scripts\ui-tests.ps1 -AppPid <ProcessId> -ArtifactDirectory <new-evidence-folder>
```

The batch generates temporary Markdown test fixtures in its evidence folder,
exercises the native folder picker, and writes a JSON report and screenshots.
Review the screenshots as well as the assertions.

To repeat only relative-link navigation against the already-open test workspace, use
a fresh evidence folder and add:

```powershell
-TestName 'Relative*'
```

<details>
<summary><strong>App icon artwork</strong></summary>

The [Editor](https://icons8.com/icon/ZjxmI7laHyrY/editor) icon is by
[Icons8](https://icons8.com).

The supplied blue layered source artwork is preserved in
[`MarkDowner/Assets/AppIcon.png`](MarkDowner/Assets/AppIcon.png).
Its original colours and transparency are retained in the title bar; the
executable and package include multi-resolution icons and light/dark taskbar
variants.

</details>

---

<p align="center">
  <strong>One folder. Plain Markdown. A little more focus.</strong>
</p>
