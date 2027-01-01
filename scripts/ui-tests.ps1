param(
    [Parameter(Mandatory)][int]$AppPid,
    [Parameter(Mandatory)][string]$ArtifactDirectory,
    [string]$TestName = '*'
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$previousWorkflowId = $env:WINAPP_UI_WORKFLOW_ID
$env:WINAPP_UI_WORKFLOW_ID = [guid]::NewGuid().ToString('N')
$results = [Collections.Generic.List[object]]::new()
$screenshots = [Collections.Generic.List[string]]::new()
$hwnd = $null

function Invoke-WinAppChecked {
    param([string[]]$Arguments)
    $global:LASTEXITCODE = $null
    $output = @(& winapp @Arguments)
    if ($null -eq $global:LASTEXITCODE -or $global:LASTEXITCODE -ne 0) {
        throw "winapp $($Arguments -join ' ') failed: $($output -join "`n")"
    }
    $output
}

function Invoke-Ui {
    param([string[]]$Arguments)
    Invoke-WinAppChecked (@('ui') + $Arguments + @('-w', "$hwnd"))
}

function Test-UI {
    param([string]$Name, [scriptblock]$Script)
    if ($Name -notlike $TestName) { return }
    try {
        & $Script | Out-Null
        $results.Add(@{ name = $Name; status = 'PASS' })
    } catch {
        $results.Add(@{ name = $Name; status = 'FAIL'; detail = "$_" })
    }
}

function Get-Elements($nodes) {
    foreach ($node in $nodes) {
        if ($null -ne $node) {
            $node
            Get-Elements $node.children
        }
    }
}

function Read-Text([string]$Selector) {
    (Invoke-Ui @('get-value', $Selector, '--json') | ConvertFrom-Json).text
}

function Save-Screenshot([string]$Name) {
    $path = Join-Path $ArtifactDirectory $Name
    if (Test-Path -LiteralPath $path) { throw "Evidence path already exists: $path" }
    Invoke-Ui @('screenshot', '--output', $path, '--json') | Out-Null
    if (-not (Test-Path -LiteralPath $path) -or (Get-Item -LiteralPath $path).Length -eq 0) {
        throw "Screenshot not delivered: $path"
    }
    $screenshots.Add($path)
}

function Invoke-DocumentLink([string]$Name) {
    $inspection = Invoke-Ui @('inspect', '--root', 'MarkdownPreview', '--type', 'Hyperlink', '--json') | ConvertFrom-Json
    $windows = @($inspection.windows | Where-Object { @($_.elements | Where-Object name -eq $Name).Count -gt 0 })
    if ($windows.Count -ne 1) { throw "Expected one WebView window containing link '$Name'." }
    Invoke-WinAppChecked @('ui', 'invoke', $Name, '--type', 'Hyperlink', '-w', "$($windows[0].hwnd)") | Out-Null
}

function Get-PreviewHeading {
    $inspection = Invoke-Ui @('inspect', 'MarkdownPreview', '--depth', '12', '--json') | ConvertFrom-Json
    $headings = @(Get-Elements @($inspection.windows.elements) | Where-Object {
        $_.automationId -eq 'make-room-for-a-good-idea' -and -not $_.isOffscreen -and $_.width -gt 0
    })
    if ($headings.Count -ne 1) { throw 'Expected one visible preview heading with measurable bounds.' }
    $headings[0]
}

function Set-ReaderScheme([string]$Name) {
    Invoke-Ui @('invoke', 'ReaderScheme')
    Invoke-WinAppChecked @('ui','wait-for',$Name,'--type','MenuItem','-t','3000','-a',"$AppPid")
    Invoke-WinAppChecked @('ui','invoke',$Name,'--type','MenuItem','-a',"$AppPid")
    Invoke-Ui @('wait-for', 'ReaderScheme', '-p', 'Name', '--value', "Markdown colours: $Name", '-t', '3000')
}

function Open-TestFolder([string]$Path) {
    Invoke-Ui @('click', 'OpenFolder')
    Start-Sleep -Seconds 1
    $windows = @(Invoke-WinAppChecked @('ui', 'list-windows', '--json') | ConvertFrom-Json)
    $picker = @($windows | Where-Object { "$($_.ownerHwnd)" -eq "$hwnd" -and $_.processName -eq 'PickerHost' })
    if ($picker.Count -ne 1) { throw 'Expected one native folder picker owned by this app.' }
    $pickerHwnd = [string]$picker[0].hwnd
    Invoke-WinAppChecked @('ui', 'set-value', '1152', $Path, '-w', $pickerHwnd)
    Invoke-WinAppChecked @('ui', 'invoke', 'Select Folder', '--type', 'Button', '-w', $pickerHwnd)
    Invoke-Ui @('wait-for', 'StatusText', '--value', 'Folder opened', '-t', '8000')
}

function Invoke-ExportPicker([string]$Format, [string]$Destination) {
    $title = switch ($Format) { 'Word' { 'Export Word document' } 'Html' { 'Export HTML' } 'Pdf' { 'Export PDF' } default { throw "Unknown export format: $Format" } }
    Invoke-Ui @('invoke', 'ExportDocument')
    Invoke-WinAppChecked @('ui','wait-for',"Export$Format",'--type','MenuItem','-t','3000','-a',"$AppPid")
    Invoke-WinAppChecked @('ui','invoke',"Export$Format",'--type','MenuItem','-a',"$AppPid")
    $timer = [Diagnostics.Stopwatch]::StartNew()
    do {
        $windows = Invoke-WinAppChecked @('ui','list-windows','-a',"$AppPid",'--json') | ConvertFrom-Json
        $picker = @($windows | Where-Object { "$($_.ownerHwnd)" -eq "$hwnd" -and $_.title -eq $title })
        if ($picker.Count -eq 1) { break }
        Start-Sleep -Milliseconds 100
    } while ($timer.Elapsed.TotalSeconds -lt 5)
    if ($picker.Count -ne 1) { throw "Expected one '$title' picker owned by the test window." }
    $dialog = [string]$picker[0].hwnd
    if (-not $Destination) {
        Invoke-WinAppChecked @('ui','invoke','2','--type','Button','-w',$dialog)
        return
    }
    if (Test-Path -LiteralPath $Destination) { throw "Test output already exists: $Destination" }
    Invoke-WinAppChecked @('ui','set-value','1001',$Destination,'--type','Edit','-w',$dialog)
    Invoke-WinAppChecked @('ui','invoke','1','--type','Button','-w',$dialog)
}

try {
    $ArtifactDirectory = [IO.Path]::GetFullPath($ArtifactDirectory)
    New-Item -ItemType Directory -Force -Path $ArtifactDirectory | Out-Null
    $windows = @(Invoke-WinAppChecked @('ui', 'list-windows', '-a', "$AppPid", '--json') | ConvertFrom-Json)
    $main = $windows | Where-Object { $_.hwnd -and $_.className -eq 'WinUIDesktopWin32WindowClass' } | Select-Object -First 1
    if (-not $main) { throw 'No local app window found.' }
    $hwnd = [string]$main.hwnd

    Test-UI 'Initial state and accessible application controls' {
        Invoke-Ui @('wait-for', 'WelcomeOpenFolder', '-t', '5000')
        Invoke-Ui @('wait-for', 'ExploreSample', '--gone', '-t', '2000')
        Invoke-Ui @('wait-for', 'A home for your Markdown', '--gone', '-t', '2000')
        Invoke-Ui @('wait-for', 'Find a note', '--gone', '-t', '2000')
        Invoke-Ui @('wait-for', 'OpenFolder', '--root', 'AppTitleBar', '-t', '3000')
        Invoke-Ui @('wait-for', 'ToggleTheme', '--root', 'AppTitleBar', '-t', '3000')
        Invoke-Ui @('wait-for', 'ReaderScheme', '--root', 'AppTitleBar', '-t', '3000')
        Invoke-Ui @('wait-for', 'SourceEditor', '--gone', '-t', '2000')
        Invoke-Ui @('wait-for', 'ExportDocument', '--gone', '-t', '2000')
        $tree = Invoke-Ui @('inspect', '--interactive', '--json') | ConvertFrom-Json
        $controls = @(Get-Elements @($tree.windows.elements) | Where-Object { $_.className -eq 'Button' -or $_.className -eq 'TextBox' })
        if ($controls.Count -lt 5) { throw 'Too few controls to audit.' }
        $missing = @($controls | Where-Object { -not $_.automationId -or -not $_.name })
        if ($missing.Count) { throw "Missing application control name or ID: $($missing | ConvertTo-Json -Compress)" }
        Save-Screenshot '01-welcome.png'
    }

    Test-UI 'Recursive test folder opens in rendered view mode' {
        $testRoot = Join-Path $ArtifactDirectory 'TestWorkspace'
        New-Item -ItemType Directory -Path (Join-Path $testRoot 'Guides\Projects') | Out-Null
        $paragraphs = (1..24 | ForEach-Object {
            "UI test paragraph $_. Verify rendering, scrolling and navigation.`r`n`r`n"
        }) -join ''
        [IO.File]::WriteAllText((Join-Path $testRoot 'Welcome.md'),
            "# Make room for a good idea.`r`n`r`n> **Overview** - Read, edit and organise local Markdown notes.`r`n`r`n" +
            "See the [writing guide](Guides/Writing.md) for an ``inline code`` example.`r`n`r`n" + $paragraphs +
            "## A place for every thought`r`n`r`n[the writing guide](Guides/Writing.md)`r`n")
        [IO.File]::WriteAllText((Join-Path $testRoot 'Guides\Writing.md'),
            "# The small writing guide`r`n`r`n[Back to the welcome note](../Welcome.md)`r`n")
        [IO.File]::WriteAllText((Join-Path $testRoot 'Guides\Projects\Ideas.md'),
            "# Ideas for a quieter workspace`r`n`r`nNested Markdown test fixture.`r`n")
        Open-TestFolder $testRoot
        Invoke-Ui @('invoke', 'Welcome.md', '--type', 'TreeItem')
        Invoke-Ui @('wait-for', 'DocumentName', '--value', 'Welcome.md', '-t', '8000')
        Invoke-Ui @('wait-for', 'Make room for a good idea.', '--root', 'MarkdownPreview', '-t', '8000')
        Invoke-Ui @('wait-for', 'SourceEditor', '--gone', '-t', '2000')
        Invoke-Ui @('wait-for', 'EditMode', '-t', '2000')
        Invoke-Ui @('wait-for', 'EditMode', '--root', 'AppTitleBar', '--gone', '-t', '2000')
        $tree = Invoke-Ui @('inspect', 'FileTree', '--depth', '5', '--json') | ConvertFrom-Json
        $items = @(Get-Elements @($tree.windows.elements))
        $note = $items | Where-Object { $_.automationId -and [IO.File]::Exists($_.automationId) -and $_.automationId.EndsWith('Welcome.md') } | Select-Object -First 1
        if (-not $note) { throw 'File path not exposed by tree item.' }
        $script:notePath = $note.automationId
        $script:original = [IO.File]::ReadAllText($notePath)
        Save-Screenshot '02-reading.png'
    }

    Test-UI 'PDF, Word and HTML export include unsaved edits without saving the note or leaving edit mode' {
        $fixture = Join-Path $ArtifactDirectory 'TestWorkspace\Welcome.md'
        Invoke-Ui @('wait-for', $fixture, '--root', 'FileTree', '-t', '3000')
        Invoke-Ui @('wait-for', 'DocumentName', '--value', 'Welcome.md', '-t', '2000')
        Invoke-Ui @('wait-for', 'SaveDocument', '-p', 'IsEnabled', '--value', 'False', '-t', '2000')
        $hash = (Get-FileHash -LiteralPath $fixture).Hash
        Invoke-Ui @('invoke', 'EditMode')
        $source = Read-Text 'SourceEditor'
        $draftLink = 'https://example.invalid/unsaved-pdf-test'
        $imageName = "export-$([guid]::NewGuid().ToString('N')).svg"
        $imagePath = Join-Path (Split-Path $fixture) $imageName
        $draft = "# Unpublished PDF heading`r`n`r`n**Draft body** for export. [Draft link]($draftLink)`r`n`r`n## Illustration`r`n`r`n![Diagram]($imageName)"
        try {
            [IO.File]::WriteAllText($imagePath, '<svg xmlns="http://www.w3.org/2000/svg" width="16" height="16"><circle cx="8" cy="8" r="6" fill="blue"/></svg>')
            Invoke-Ui @('set-value', 'SourceEditor', $draft)
            Invoke-ExportPicker Pdf
            Invoke-Ui @('wait-for', 'StatusText', '--value', 'Unsaved changes', '-t', '3000')
            Invoke-Ui @('wait-for', 'OpenFolder', '-p', 'IsEnabled', '--value', 'True', '-t', '3000')
            $pdf = Join-Path $ArtifactDirectory 'unsaved-draft.pdf'
            Invoke-ExportPicker Pdf $pdf
            Invoke-Ui @('wait-for', 'StatusText', '--value', 'Exported unsaved-draft.pdf / unsaved changes', '-t', '10000')
            $word = Join-Path $ArtifactDirectory 'unsaved-draft.docx'
            Invoke-ExportPicker Word $word
            Invoke-Ui @('wait-for', 'StatusText', '--value', 'Exported unsaved-draft.docx / unsaved changes', '-t', '10000')
            $package = [IO.Compression.ZipFile]::OpenRead($word)
            try {
                $reader = [IO.StreamReader]::new($package.GetEntry('word/document.xml').Open())
                try { $document = [xml]$reader.ReadToEnd() } finally { $reader.Dispose() }
                if ($document.DocumentElement.InnerText -notlike '*Unpublished PDF heading*') { throw 'The Word document does not contain the draft heading.' }
            } finally { $package.Dispose() }
            $html = Join-Path $ArtifactDirectory 'unsaved-draft.html'
            Invoke-ExportPicker Html $html
            Invoke-Ui @('wait-for', 'StatusText', '--value', 'Exported unsaved-draft.html / unsaved changes', '-t', '10000')
            $page = [IO.File]::ReadAllText($html)
            if (-not ($page.Contains('href="#unpublished-pdf-heading"') -and $page.Contains('<strong>Draft body</strong>') -and $page.Contains('data:image/svg+xml;base64,'))) {
                throw 'Expected the draft heading in the table of contents, formatted draft text, and an embedded image.'
            }
            Invoke-Ui @('wait-for', 'SaveDocument', '-p', 'IsEnabled', '--value', 'True', '-t', '2000')
            if ((Read-Text 'SourceEditor').ReplaceLineEndings() -cne $draft.ReplaceLineEndings()) { throw 'Export changed the editor text.' }
            if ((Get-FileHash -LiteralPath $fixture).Hash -ne $hash) { throw 'Export wrote to the Markdown file.' }
            $pdfData = [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($pdf))
            if (-not $pdfData.StartsWith('%PDF-') -or -not $pdfData.Contains($draftLink)) {
                throw 'Expected a PDF with the link annotation from the unsaved draft, not the previous preview.'
            }
        } finally {
            [IO.File]::Delete($imagePath)
            Invoke-Ui @('set-value', 'SourceEditor', $source)
            Invoke-Ui @('wait-for', 'SaveDocument', '-p', 'IsEnabled', '--value', 'False', '-t', '3000')
            Invoke-Ui @('invoke', 'EditMode')
        }
    }

    Test-UI 'Reading page switches between centred and left-aligned without changing the document' {
        Invoke-Ui @('wait-for', 'LeftAlignPreview', '--value', 'Off', '-t', '2000')
        Invoke-Ui @('invoke', 'ToggleExplorer')
        Invoke-Ui @('invoke', 'ToggleContents')
        Invoke-Ui @('wait-for', 'FileTree', '--gone', '-t', '2000')
        Invoke-Ui @('wait-for', 'ContentsList', '--gone', '-t', '2000')
        try {
            Start-Sleep -Milliseconds 500
            $centred = Get-PreviewHeading
            Save-Screenshot '08-centred-page.png'
            Invoke-Ui @('click', 'LeftAlignPreview')
            Invoke-Ui @('wait-for', 'LeftAlignPreview', '--value', 'On', '-t', '2000')
            Start-Sleep -Milliseconds 250
            $left = Get-PreviewHeading
            if ($centred.x - $left.x -lt 32) { throw 'Reading content did not move to the left.' }
            if ([Math]::Abs($centred.y - $left.y) -gt 2) { throw 'Changing alignment moved the vertical reading position.' }
            Save-Screenshot '09-left-aligned-page.png'

            Invoke-Ui @('invoke', 'EditMode')
            Invoke-Ui @('wait-for', 'SourceEditor', '-t', '2000')
            Invoke-Ui @('wait-for', 'LeftAlignPreview', '--gone', '-t', '2000')
            $source = Read-Text 'SourceEditor'
            Invoke-Ui @('invoke', 'EditMode')
            Invoke-Ui @('wait-for', 'Make room for a good idea.', '--root', 'MarkdownPreview', '-t', '5000')
            Start-Sleep -Milliseconds 250
            if ([Math]::Abs((Get-PreviewHeading).x - $left.x) -gt 2) { throw 'Returning from editing lost left alignment.' }
            Invoke-Ui @('invoke', 'ToggleTheme')
            Invoke-Ui @('wait-for', 'Make room for a good idea.', '--root', 'MarkdownPreview', '-t', '5000')
            Start-Sleep -Milliseconds 250
            if ([Math]::Abs((Get-PreviewHeading).x - $left.x) -gt 2) { throw 'Changing theme lost left alignment.' }
            Invoke-Ui @('invoke', 'ToggleTheme')
            Invoke-Ui @('wait-for', 'SaveDocument', '-p', 'IsEnabled', '--value', 'False', '-t', '2000')

            Invoke-Ui @('click', 'LeftAlignPreview')
            Invoke-Ui @('wait-for', 'LeftAlignPreview', '--value', 'Off', '-t', '2000')
            Start-Sleep -Milliseconds 250
            if ([Math]::Abs((Get-PreviewHeading).x - $centred.x) -gt 2) { throw 'Centred layout was not restored.' }
            Invoke-Ui @('invoke', 'EditMode')
            Invoke-Ui @('wait-for', 'SourceEditor', '--value', $source, '-t', '2000')
            Invoke-Ui @('invoke', 'EditMode')
        } finally {
            Invoke-Ui @('invoke', 'ToggleExplorer')
            Invoke-Ui @('invoke', 'ToggleContents')
        }
    }

    Test-UI 'Nested folders expand and select Markdown documents' {
        Invoke-Ui @('invoke', 'Guides', '--type', 'TreeItem', '--action', 'expand')
        Invoke-Ui @('wait-for', 'Writing.md', '--type', 'TreeItem', '-t', '3000')
        Invoke-Ui @('invoke', 'Projects', '--type', 'TreeItem', '--action', 'expand')
        Invoke-Ui @('invoke', 'Ideas.md', '--type', 'TreeItem')
        Invoke-Ui @('wait-for', 'DocumentName', '--value', 'Ideas.md', '-t', '3000')
        Invoke-Ui @('wait-for', 'Ideas for a quieter workspace', '--root', 'MarkdownPreview', '-t', '5000')
        Invoke-Ui @('invoke', 'Welcome.md', '--type', 'TreeItem')
        Invoke-Ui @('wait-for', 'DocumentName', '--value', 'Welcome.md', '-t', '3000')
    }

    Test-UI 'Contents navigation reaches the actual rendered section' {
        Invoke-Ui @('invoke', 'A place for every thought', '--root', 'ContentsList', '--type', 'ListItem')
        Invoke-Ui @('wait-for', 'StatusText', '--value', 'Section: A place for every thought', '-t', '3000')
        $tree = Invoke-Ui @('inspect', 'MarkdownPreview', '--depth', '20', '--json') | ConvertFrom-Json
        $heading = @(Get-Elements @($tree.windows.elements) | Where-Object {
            $_.name -eq 'A place for every thought' -and -not $_.isOffscreen
        })
        if (-not $heading.Count) { throw 'Target heading is not visible in the viewer.' }
        Save-Screenshot '03-section.png'
    }

    Test-UI 'Contents pane can be hidden and restored' {
        Invoke-Ui @('invoke', 'ToggleContents')
        Invoke-Ui @('wait-for', 'ContentsList', '--gone', '-t', '2000')
        Invoke-Ui @('invoke', 'ToggleContents')
        Invoke-Ui @('wait-for', 'ContentsList', '-t', '2000')
    }

    Test-UI 'Edit mode provides the full Markdown toolbar' {
        Invoke-Ui @('invoke', 'EditMode')
        Invoke-Ui @('wait-for', 'SourceEditor', '-t', '2000')
        foreach ($id in @('FormatHeading','FormatBold','FormatItalic','FormatStrike','FormatLink','FormatList','FormatNumbered','FormatQuote','FormatCode')) {
            Invoke-Ui @('wait-for', $id, '-t', '2000')
        }
        Invoke-Ui @('set-value', 'SourceEditor', 'word')
        Invoke-Ui @('send-keys', 'ctrl+a', '--target', 'SourceEditor', '--via', 'send-input')
        Invoke-Ui @('invoke', 'FormatBold')
        Invoke-Ui @('wait-for', 'SourceEditor', '--value', '**word**', '-t', '2000')
        Save-Screenshot '04-editing.png'
    }

    Test-UI 'Unsaved edits survive refresh and cancellation' {
        Invoke-Ui @('invoke', 'RefreshFolder')
        Invoke-Ui @('wait-for', 'SourceEditor', '--value', '**word**', '-t', '2000')
        Invoke-Ui @('invoke', 'Welcome.md', '--type', 'TreeItem')
        Invoke-Ui @('invoke', 'Guides', '--type', 'TreeItem', '--action', 'expand')
        Invoke-Ui @('invoke', 'Writing.md', '--type', 'TreeItem')
        Invoke-Ui @('wait-for', 'Close', '--class-name', 'Button', '-t', '2000')
        Save-Screenshot '05-unsaved.png'
        Invoke-Ui @('invoke', 'Close', '--class-name', 'Button')
        Invoke-Ui @('wait-for', 'SourceEditor', '--value', '**word**', '-t', '2000')
        Invoke-Ui @('wait-for', 'DocumentName', '--value', 'Welcome.md', '-t', '2000')
    }

    Test-UI 'Saving changes the original file and restores clean state' {
        Invoke-Ui @('invoke', 'SaveDocument')
        Invoke-Ui @('wait-for', 'StatusText', '--value', 'All changes saved', '-t', '3000')
        if ([IO.File]::ReadAllText($notePath) -ne '**word**') { throw 'Save did not persist editor contents.' }
        Invoke-Ui @('invoke', 'EditMode')
        Invoke-Ui @('wait-for', 'word', '--root', 'MarkdownPreview', '--type', 'Text', '-t', '5000')
        Invoke-Ui @('invoke', 'EditMode')
        Invoke-Ui @('set-value', 'SourceEditor', $original)
        Invoke-Ui @('invoke', 'SaveDocument')
        Invoke-Ui @('wait-for', 'StatusText', '--value', 'All changes saved', '-t', '3000')
        $saved = [IO.File]::ReadAllText($notePath)
        if ($saved.ReplaceLineEndings("`n") -ne $original.ReplaceLineEndings("`n")) { throw 'Test document restore differs from original.' }
        if ($saved -ne $original) { throw 'Saving changed the original line ending convention.' }
        Invoke-Ui @('invoke', 'EditMode')
    }

    Test-UI 'Markdown colour schemes preserve the note and reading position' {
        $button = Invoke-Ui @('get-property', 'ReaderScheme', '--root', 'AppTitleBar', '-p', 'Name', '--json') | ConvertFrom-Json
        if ($button.properties.Name -notmatch '^Markdown colours: (\w+)$') { throw 'No active Markdown scheme reported.' }
        $previousScheme = $Matches[1]
        Invoke-Ui @('invoke', 'EditMode')
        Invoke-Ui @('wait-for', 'SourceEditor', '-t', '2000')
        $source = Read-Text 'SourceEditor'
        Invoke-Ui @('invoke', 'EditMode')
        try {
            foreach ($name in 'Graphite','Ocean','Amber','Forest','Rose','Iris') {
                Set-ReaderScheme $name
                Invoke-Ui @('wait-for', 'Make room for a good idea.', '--root', 'MarkdownPreview', '-t', '3000')
                Invoke-Ui @('wait-for', 'SaveDocument', '-p', 'IsEnabled', '--value', 'False', '-t', '2000')
                Save-Screenshot "scheme-$name.png"
            }
            Invoke-Ui @('invoke', 'A place for every thought', '--root', 'ContentsList', '--type', 'ListItem')
            Set-ReaderScheme 'Graphite'
            $section = Invoke-Ui @('inspect', 'MarkdownPreview', '--depth', '16', '--json') | ConvertFrom-Json
            $visible = Get-Elements @($section.windows.elements) | Where-Object {
                $_.automationId -eq 'a-place-for-every-thought' -and -not $_.isOffscreen
            }
            if (-not $visible) { throw 'Changing scheme lost the current reading position.' }
            Invoke-Ui @('invoke', 'EditMode')
            Invoke-Ui @('wait-for', 'SourceEditor', '-t', '2000')
            Set-ReaderScheme 'Rose'
            if ((Read-Text 'SourceEditor') -cne $source) {
                throw 'Changing the reading palette modified the Markdown source.'
            }
            Invoke-Ui @('invoke', 'EditMode')
            Invoke-Ui @('wait-for', 'ReaderScheme', '-p', 'Name', '--value', 'Markdown colours: Rose', '-t', '2000')
        } finally { Set-ReaderScheme $previousScheme }
    }

    Test-UI 'Both light and dark document themes are usable' {
        Invoke-Ui @('invoke', 'ToggleTheme')
        Invoke-Ui @('wait-for', 'Make room for a good idea.', '--root', 'MarkdownPreview', '-t', '5000')
        Invoke-Ui @('hover', 'DocumentName')
        Start-Sleep -Milliseconds 500
        Save-Screenshot '06-alternate-theme.png'
        Invoke-Ui @('invoke', 'ToggleTheme')
        Invoke-Ui @('wait-for', 'Make room for a good idea.', '--root', 'MarkdownPreview', '-t', '5000')
    }

    Test-UI 'Keyboard mode switching works without dirtying the document' {
        for ($cycle = 0; $cycle -lt 2; $cycle++) {
            Invoke-Ui @('focus')
            Invoke-Ui @('click', 'MarkdownPreview')
            Invoke-Ui @('send-keys', 'ctrl+e', '--via', 'send-input')
            Invoke-Ui @('wait-for', 'SourceEditor', '-t', '2000')
            Invoke-Ui @('wait-for', 'SourceEditor', '-p', 'HasKeyboardFocus', '--value', 'True', '-t', '2000')
            if ($cycle -eq 0) { Save-Screenshot '10-keyboard-editing.png' }
            Invoke-Ui @('send-keys', 'ctrl+e', '--target', 'SourceEditor', '--via', 'send-input')
            Invoke-Ui @('wait-for', 'SourceEditor', '--gone', '-t', '2000')
            Invoke-Ui @('wait-for', 'SaveDocument', '-p', 'IsEnabled', '--value', 'False', '-t', '2000')
            if ($cycle -eq 0) {
                Invoke-Ui @('invoke', 'ToggleTheme')
                Invoke-Ui @('wait-for', 'Make room for a good idea.', '--root', 'MarkdownPreview', '-t', '5000')
                Invoke-Ui @('invoke', 'ToggleTheme')
                Invoke-Ui @('wait-for', 'Make room for a good idea.', '--root', 'MarkdownPreview', '-t', '5000')
            }
        }
        Save-Screenshot '11-keyboard-reading.png'
    }

    Test-UI 'Closing with unsaved edits can be cancelled without data loss' {
        Invoke-Ui @('invoke', 'EditMode')
        Invoke-Ui @('set-value', 'SourceEditor', 'temporary close check')
        $inspection = Invoke-Ui @('inspect', '--interactive', '--json') | ConvertFrom-Json
        $nativeClose = Get-Elements @($inspection.windows.elements) | Where-Object {
            $_.automationId -eq 'Close' -and -not $_.className -and -not $_.isOffscreen
        } | Select-Object -First 1
        if (-not $nativeClose) { throw 'Native close control not found.' }
        Invoke-Ui @('invoke', $nativeClose.selector)
        Invoke-Ui @('wait-for', 'Close', '--class-name', 'Button', '-t', '3000')
        Invoke-Ui @('invoke', 'Close', '--class-name', 'Button')
        Invoke-Ui @('wait-for', 'SourceEditor', '--value', 'temporary close check', '-t', '3000')
        Invoke-Ui @('set-value', 'SourceEditor', $original)
        Invoke-Ui @('wait-for', 'SaveDocument', '-p', 'IsEnabled', '--value', 'False', '-t', '2000')
        Invoke-Ui @('invoke', 'EditMode')
    }

    Test-UI 'Relative Markdown links navigate within the selected folder' {
        Invoke-Ui @('invoke', 'A place for every thought', '--root', 'ContentsList', '--type', 'ListItem')
        Invoke-DocumentLink 'the writing guide'
        Invoke-Ui @('wait-for', 'DocumentName', '--value', 'Writing.md', '-t', '5000')
        Invoke-Ui @('wait-for', 'The small writing guide', '--root', 'MarkdownPreview', '-t', '5000')
        Invoke-DocumentLink 'Back to the welcome note'
        Invoke-Ui @('wait-for', 'DocumentName', '--value', 'Welcome.md', '-t', '5000')
        Invoke-Ui @('wait-for', 'Make room for a good idea.', '--root', 'MarkdownPreview', '-t', '5000')
        Invoke-Ui @('hover', 'DocumentName')
        Start-Sleep -Milliseconds 500
        Invoke-Ui @('wait-for', "Preview couldn't load", '--gone', '-t', '2000')
        Save-Screenshot '07-relative-links.png'
    }

    Test-UI 'Native folder picker loads a user-selected root' {
        Open-TestFolder ([IO.Path]::GetDirectoryName($notePath))
        Invoke-Ui @('invoke', 'Welcome.md', '--type', 'TreeItem')
        Invoke-Ui @('wait-for', 'Make room for a good idea.', '--root', 'MarkdownPreview', '-t', '5000')
    }
} catch {
    $results.Add(@{ name = 'Target setup / execution'; status = 'FAIL'; detail = "$_" })
} finally {
    try { Invoke-WinAppChecked @('ui', 'yield') | Out-Null }
    catch { $results.Add(@{ name = 'Release workflow'; status = 'FAIL'; detail = "$_" }) }
    $env:WINAPP_UI_WORKFLOW_ID = $previousWorkflowId
}

$failed = @($results | Where-Object status -eq 'FAIL').Count
$report = [ordered]@{
    target = 'local'; appPid = $AppPid
    passed = $results.Count - $failed; failed = $failed
    results = @($results.ToArray()); screenshots = @($screenshots.ToArray())
}
$report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $ArtifactDirectory 'test-results.json') -Encoding utf8
$report | ConvertTo-Json -Depth 8
if ($failed) { exit 1 }
