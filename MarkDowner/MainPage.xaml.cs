using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using MarkDowner.Core;
using MarkDowner.ViewModels;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.Web.WebView2.Core;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage.Pickers;
using Microsoft.UI.System;
using Windows.System;

namespace MarkDowner;

public sealed partial class MainPage : Page
{
    private const int KeyboardHookType = 2;
    private DocumentFile? currentFile;
    private string documentRoot = "";
    private IReadOnlyList<DocumentNode>? droppedFiles;
    private bool viewerReady;
    private bool allowClose;
    private bool closingDialog;
    private string? pendingAnchor;
    private string? trustedPreviewAddress;
    private ulong previewNavigationId;
    private TaskCompletionSource<bool>? previewLoaded;
    private ThemeSettings? themeSettings;
    private readonly ReaderPreferences preferences = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MarkDowner"));
    internal ReaderScheme ActiveReaderScheme { get; private set; } = ReaderScheme.Classic;
    private KeyboardHookProcedure? keyboardHookProcedure;
    private nint keyboardHook;
    private readonly DispatcherTimer outlineTimer = new() { Interval = TimeSpan.FromMilliseconds(450) };

    public MainPageViewModel ViewModel { get; } = new();

    public MainPage()
    {
        InitializeComponent();
        try { ActiveReaderScheme = preferences.Load(); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            ShowError("Couldn't load Markdown colours", ex.Message);
        }
        ViewModel.PropertyChanged += ViewModel_PropertyChanged;
        outlineTimer.Tick += (_, _) =>
        {
            outlineTimer.Stop();
            UpdateOutline(MarkdownDocument.Render(ViewModel.SourceText));
        };
        SizeChanged += (_, _) => UpdatePaneWidths();
    }

    public static Visibility Visible(bool value) => value ? Visibility.Visible : Visibility.Collapsed;
    public static Visibility Hidden(bool value) => Visible(!value);
    public static Visibility ViewVisible(bool document, bool editing) => Visible(document && !editing);

    private async void Page_Loaded(object sender, RoutedEventArgs e)
    {
        App.Window.AppWindow.Closing += Window_Closing;
        App.Window.Closed += Window_Closed;
        await RunAsync(async () =>
        {
            themeSettings = ThemeSettings.CreateForWindowId(App.Window.AppWindow.Id);
            themeSettings.Changed += ThemeSettings_Changed;
            await Preview.EnsureCoreWebView2Async();
            var core = Preview.CoreWebView2;
            core.Settings.IsScriptEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsWebMessageEnabled = false;
            core.Settings.AreHostObjectsAllowed = false;
            core.NavigationStarting += Preview_NavigationStarting;
            core.NewWindowRequested += Preview_NewWindowRequested;
            core.DownloadStarting += (_, args) => args.Cancel = true;
            core.PermissionRequested += (_, args) => args.State = CoreWebView2PermissionState.Deny;
            core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.Image);
            core.WebResourceRequested += Preview_WebResourceRequested;
            core.NavigationCompleted += Preview_NavigationCompleted;
            core.ProcessFailed += (_, args) =>
            {
                previewLoaded?.TrySetResult(false);
                ShowError("Preview stopped", $"The Markdown viewer stopped ({args.ProcessFailedKind}). Save your edits and restart MarkDowner.");
            };
            viewerReady = true;
            // WebView2 consumes keyboard input before XAML. Intercept only this app's UI thread.
            keyboardHookProcedure = KeyboardShortcut;
            keyboardHook = SetWindowsHookEx(KeyboardHookType, keyboardHookProcedure, 0, GetCurrentThreadId());
            if (keyboardHook == 0)
            {
                var error = new Win32Exception(Marshal.GetLastWin32Error());
                throw new Win32Exception(error.NativeErrorCode, $"Couldn't enable the document keyboard shortcut: {error.Message}");
            }
        });
        UpdatePaneWidths();
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ViewModel.IsDirty))
        {
            App.Window.Title = currentFile is null ? "MarkDowner" :
                $"{ViewModel.DocumentName}{(ViewModel.IsDirty ? " *" : "")} - MarkDowner";
            if (ViewModel.IsDirty)
                ViewModel.Status = "Unsaved changes";
        }
        if (e.PropertyName == nameof(ViewModel.SourceText) && ViewModel.HasDocument)
        {
            outlineTimer.Stop();
            outlineTimer.Start();
        }
    }

    private async Task RunAsync(Func<Task> action)
    {
        if (ViewModel.IsBusy)
            return;
        ViewModel.IsBusy = true;
        FileTree.IsEnabled = false;
        DocumentHeader.IsHitTestVisible = false;
        FormattingBar.IsEnabled = false;
        SourceEditor.IsReadOnly = true;
        try
        {
            await action();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException
                                       or ArgumentException or InvalidOperationException or Win32Exception)
        {
            ShowError("Couldn't complete that action", ex.Message);
        }
        finally
        {
            FileTree.IsEnabled = true;
            DocumentHeader.IsHitTestVisible = true;
            FormattingBar.IsEnabled = true;
            SourceEditor.IsReadOnly = false;
            ViewModel.IsBusy = false;
        }
    }

    private void ShowError(string title, string message)
    {
        MessageBar.Title = title;
        MessageBar.Message = message;
        MessageBar.Severity = InfoBarSeverity.Error;
        MessageBar.IsOpen = true;
        ViewModel.Status = title;
    }

    private async void OpenFolder_Click(object sender, RoutedEventArgs e) => await OpenFolderAsync();

    internal Task OpenFolderAsync() => RunAsync(async () =>
    {
        var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        picker.FileTypeFilter.Add("*");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, App.WindowHandle);
        var folder = await picker.PickSingleFolderAsync();
        if (folder is not null && await ConfirmUnsavedAsync())
            await LoadFolderAsync(folder.Path);
    });

    private void Files_DragOver(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
            return;
        e.Handled = true;
        e.AcceptedOperation = ViewModel.IsBusy ? DataPackageOperation.None : DataPackageOperation.Copy;
        e.DragUIOverride.Caption = "Open Markdown files";
    }

    private async void Files_Drop(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
            return;
        e.Handled = true;
        if (ViewModel.IsBusy)
            return;
        var deferral = e.GetDeferral();
        await RunAsync(async () =>
        {
            string[] paths;
            try { paths = (await e.DataView.GetStorageItemsAsync()).Select(item => item.Path).ToArray(); }
            finally { deferral.Complete(); }

            var selection = await Task.Run(() => DocumentStore.SelectFiles(paths));
            if (selection.Nodes.Count == 0)
            {
                ShowError("No Markdown files to open", selection.Warnings.FirstOrDefault() ?? "Drop .md or .markdown files from File Explorer.");
                return;
            }
            if (!await ConfirmUnsavedAsync())
                return;

            await OpenDocumentAsync(selection.Nodes[0].Path, null);
            droppedFiles = selection.Nodes;
            ViewModel.RootPath = "";
            ViewModel.FolderName = "Dropped files";
            FileFilter.Text = "";
            ViewModel.SetFiles(droppedFiles, "");
            ViewModel.ShowExplorer = true;
            UpdatePaneWidths();
            UpdateTreeHint();
            SelectCurrentFile();
            ShowScanWarnings(selection);
        });
    }

    private async Task LoadFolderAsync(string root)
    {
        if (!Directory.Exists(root))
            throw new DirectoryNotFoundException("The selected folder is no longer available.");
        ViewModel.Status = "Reading folder...";
        var scan = await Task.Run(() => DocumentStore.Scan(root));
        droppedFiles = null;
        ViewModel.RootPath = root;
        ViewModel.FolderName = new DirectoryInfo(root).Name;
        ViewModel.SetFiles(scan.Nodes, FileFilter.Text);
        currentFile = null;
        ViewModel.HasDocument = false;
        ViewModel.IsEditing = false;
        ViewModel.SourceText = "";
        ViewModel.MarkSaved("");
        ViewModel.DocumentName = "Pick a note. Find your focus.";
        ViewModel.DocumentPath = "Choose a Markdown file from the explorer.";
        ViewModel.Sections.Clear();
        ContentsHint.Visibility = Visibility.Visible;
        App.Window.Title = "MarkDowner";
        UpdateTreeHint();
        ViewModel.Status = scan.Nodes.Count == 0 ? "No Markdown files found" : "Folder opened";
        ShowScanWarnings(scan);
    }

    private void ShowScanWarnings(FolderScan scan)
    {
        MessageBar.IsOpen = scan.Warnings.Count > 0;
        if (scan.Warnings.Count == 0)
            return;
        MessageBar.Title = $"{scan.Warnings.Count} item(s) couldn't be included";
        MessageBar.Message = string.Join(Environment.NewLine, scan.Warnings.Take(3));
        MessageBar.Severity = InfoBarSeverity.Warning;
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        if (ViewModel.RootPath.Length == 0 && droppedFiles is null)
            return;
        var selection = droppedFiles;
        var scan = await Task.Run(() => selection is null ? DocumentStore.Scan(ViewModel.RootPath) :
            DocumentStore.SelectFiles(selection.Select(item => item.Path)));
        ViewModel.SetFiles(scan.Nodes, FileFilter.Text);
        UpdateTreeHint();
        SelectCurrentFile();
        ShowScanWarnings(scan);
        var refreshed = selection is null ? "Folder refreshed" : "Dropped files refreshed";
        ViewModel.Status = ViewModel.IsDirty ? refreshed + " / unsaved edits preserved" : refreshed;
    });

    private async void FileTree_ItemInvoked(TreeView sender, TreeViewItemInvokedEventArgs args)
    {
        if (args.InvokedItem is not ExplorerItem { IsFolder: false } item)
            return;
        await RunAsync(async () =>
        {
            if (currentFile?.Path == item.Path && ViewModel.IsDirty)
                return;
            if (await ConfirmUnsavedAsync())
                await OpenDocumentAsync(item.Path, droppedFiles is null ? ViewModel.RootPath : null);
        });
        SelectCurrentFile();
    }

    private async Task OpenDocumentAsync(string path, string? workspaceRoot)
    {
        var root = workspaceRoot ?? Path.GetDirectoryName(path)!;
        path = DocumentStore.ResolveInsideRoot(root, path);
        if (!DocumentStore.IsMarkdown(path))
            throw new IOException("Only .md and .markdown documents can be opened.");
        var file = await DocumentStore.ReadAsync(path);
        var rendered = await Task.Run(() => MarkdownDocument.Render(file.Text));
        NavigatePreview(rendered, file.Path, root);
        documentRoot = root;
        currentFile = file;
        ViewModel.Open(file, workspaceRoot);
        UpdateOutline(rendered);
        SetEditLabel();
        App.Window.Title = $"{ViewModel.DocumentName} - MarkDowner";
        MessageBar.IsOpen = false;
        SelectCurrentFile();
    }

    private void SelectCurrentFile()
    {
        if (currentFile is not null)
            FileTree.SelectedItem = FindItem(ViewModel.Files, currentFile.Path);
    }

    private static ExplorerItem? FindItem(IEnumerable<ExplorerItem> items, string path)
    {
        foreach (var item in items)
        {
            if (item.Path.Equals(path, StringComparison.OrdinalIgnoreCase))
                return item;
            if (FindItem(item.Children, path) is { } child)
                return child;
        }
        return null;
    }

    private void FileFilter_TextChanged(object sender, TextChangedEventArgs e)
    {
        ViewModel.FilterFiles(FileFilter.Text);
        UpdateTreeHint();
        SelectCurrentFile();
    }

    private void UpdateTreeHint()
    {
        TreeHint.Visibility = ViewModel.Files.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        TreeHint.Text = droppedFiles is null && ViewModel.RootPath.Length == 0 ? "Choose a folder or drop Markdown files to begin." :
            FileFilter.Text.Length > 0 ? "No matching files." : droppedFiles is null ? "No Markdown files in this folder." : "No dropped files available.";
    }

    private async void Edit_Click(object sender, RoutedEventArgs e) => await ToggleEditAsync();

    private Task ToggleEditAsync() => RunAsync(async () =>
    {
        if (currentFile is null)
            return;
        if (ViewModel.IsEditing)
        {
            var rendered = await Task.Run(() => MarkdownDocument.Render(ViewModel.SourceText));
            NavigatePreview(rendered, currentFile.Path);
            UpdateOutline(rendered);
        }
        ViewModel.IsEditing = !ViewModel.IsEditing;
        ViewModel.Status = ViewModel.IsDirty ? "Unsaved changes" : ViewModel.IsEditing ? "Edit mode" : "View mode";
        SetEditLabel();
        if (ViewModel.IsEditing)
            SourceEditor.Focus(FocusState.Programmatic);
    });

    private void SetEditLabel()
    {
        EditLabel.Text = ViewModel.IsEditing ? "View" : "Edit";
        EditIcon.Glyph = ViewModel.IsEditing ? "\uE890" : "\uE70F";
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(EditButton, ViewModel.IsEditing ? "View document" : "Edit document");
    }

    private async void Save_Click(object sender, RoutedEventArgs e) => await RunAsync(SaveDocumentAsync);

    private enum ExportFormat { Pdf, Word, Html }

    private async void ExportPdf_Click(object sender, RoutedEventArgs e) => await ExportAsync(ExportFormat.Pdf);
    private async void ExportWord_Click(object sender, RoutedEventArgs e) => await ExportAsync(ExportFormat.Word);
    private async void ExportHtml_Click(object sender, RoutedEventArgs e) => await ExportAsync(ExportFormat.Html);

    private Task ExportAsync(ExportFormat format) => RunAsync(async () =>
    {
        if (currentFile is null)
            return;
        var (extension, label, title) = format switch
        {
            ExportFormat.Pdf => (".pdf", "PDF document", "Export PDF"),
            ExportFormat.Word => (".docx", "Word document", "Export Word document"),
            ExportFormat.Html => (".html", "HTML document", "Export HTML"),
            _ => throw new ArgumentOutOfRangeException(nameof(format))
        };
        var picker = new Microsoft.Windows.Storage.Pickers.FileSavePicker(App.Window.AppWindow.Id)
        {
            Title = title,
            SuggestedFileName = Path.GetFileNameWithoutExtension(currentFile.Path),
            SuggestedStartFolder = Path.GetDirectoryName(currentFile.Path),
            DefaultFileExtension = extension,
            ShowOverwritePrompt = true
        };
        picker.FileTypeChoices.Add(label, [extension]);
        var destination = await picker.PickSaveFileAsync();
        if (destination is null)
            return;
        if (!Path.GetExtension(destination.Path).Equals(extension, StringComparison.OrdinalIgnoreCase))
            throw new IOException($"Choose a filename ending in {extension}. No file was exported.");

        var temporary = Path.Combine(Path.GetDirectoryName(destination.Path)!, $"{Guid.NewGuid():N}{extension}");
        try
        {
            var source = ViewModel.SourceText;
            var path = currentFile.Path;
            if (format == ExportFormat.Html)
            {
                var dark = ActualTheme == ElementTheme.Dark;
                var scheme = ActiveReaderScheme;
                var leftAligned = ViewModel.LeftAlignPreview;
                await Task.Run(() => HtmlExport.WriteAsync(temporary, source, documentRoot, path, scheme, dark, leftAligned));
            }
            else if (format == ExportFormat.Word)
                await Task.Run(() => WordExport.WriteAsync(temporary, source, documentRoot, path));
            else
                await WritePdfAsync(temporary, source, path);
            File.Move(temporary, destination.Path, overwrite: true);
        }
        finally { File.Delete(temporary); }
        ViewModel.Status = $"Exported {Path.GetFileName(destination.Path)}" + (ViewModel.IsDirty ? " / unsaved changes" : "");
    });

    private async Task WritePdfAsync(string temporary, string source, string notePath)
    {
        if (ViewModel.IsEditing)
            NavigatePreview(await Task.Run(() => MarkdownDocument.Render(source)), notePath);
        try
        {
            if (previewLoaded is null || !await previewLoaded.Task.WaitAsync(TimeSpan.FromSeconds(30)))
                throw new IOException("The document preview couldn't load. No PDF was exported.");
        }
        catch (TimeoutException ex) { throw new IOException("The document preview didn't finish loading. Try exporting again.", ex); }

        var core = Preview.CoreWebView2;
        var settings = core.Environment.CreatePrintSettings();
        settings.ShouldPrintBackgrounds = true;
        settings.ShouldPrintHeaderAndFooter = false;
        if (!await core.PrintToPdfAsync(temporary, settings))
            throw new IOException("WebView2 couldn't export this document to PDF.");
    }

    private async Task SaveDocumentAsync()
    {
        if (currentFile is null || !ViewModel.IsDirty)
            return;
        DocumentStore.ResolveInsideRoot(documentRoot, currentFile.Path);
        var text = ViewModel.SourceText;
        currentFile = await DocumentStore.SaveAsync(currentFile, text);
        ViewModel.MarkSaved(text);
        MessageBar.IsOpen = false;
    }

    private async Task<bool> ConfirmUnsavedAsync()
    {
        if (!ViewModel.IsDirty)
            return true;
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = ActualTheme,
            Title = $"Save changes to {ViewModel.DocumentName}?",
            Content = "Your changes haven't been saved. Save them before leaving, or discard them.",
            PrimaryButtonText = "Save changes",
            SecondaryButtonText = "Discard changes",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary
        };
        var result = await dialog.ShowAsync();
        if (result == ContentDialogResult.Primary)
        {
            await SaveDocumentAsync();
            return !ViewModel.IsDirty;
        }
        return result == ContentDialogResult.Secondary;
    }

    private async void Window_Closing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (allowClose)
            return;
        if (ViewModel.IsBusy || closingDialog)
        {
            args.Cancel = true;
            return;
        }
        if (!ViewModel.IsDirty)
        {
            Preview.Close();
            return;
        }
        args.Cancel = true;
        closingDialog = true;
        try
        {
            await RunAsync(async () =>
            {
                if (await ConfirmUnsavedAsync())
                {
                    allowClose = true;
                    Preview.Close();
                    App.Window.Close();
                }
            });
        }
        finally
        {
            closingDialog = false;
        }
    }

    private void Format_Click(object sender, RoutedEventArgs e)
    {
        if (sender is AppBarButton { Tag: string command })
            Format(command);
    }

    private void Format(string command)
    {
        if (!ViewModel.IsEditing || ViewModel.IsBusy)
            return;
        var text = SourceEditor.Text;
        var start = SourceEditor.SelectionStart;
        var length = SourceEditor.SelectionLength;
        var edit = command switch
        {
            "bold" => MarkdownFormatting.Wrap(text, start, length, "**", "**", "bold text"),
            "italic" => MarkdownFormatting.Wrap(text, start, length, "*", "*", "italic text"),
            "strike" => MarkdownFormatting.Wrap(text, start, length, "~~", "~~", "text"),
            "link" => MarkdownFormatting.Wrap(text, start, length, "[", "](https://example.com)", "link text"),
            "code" => MarkdownFormatting.CodeBlock(text, start, length),
            "heading" => MarkdownFormatting.PrefixLines(text, start, length, "## "),
            "list" => MarkdownFormatting.PrefixLines(text, start, length, "- "),
            "numbered" => MarkdownFormatting.PrefixLines(text, start, length, "1. "),
            "quote" => MarkdownFormatting.PrefixLines(text, start, length, "> "),
            _ => throw new ArgumentOutOfRangeException(nameof(command))
        };
        ViewModel.SourceText = edit.Text;
        SourceEditor.Select(edit.SelectionStart, edit.SelectionLength);
        SourceEditor.Focus(FocusState.Programmatic);
    }

    private void UpdateOutline(RenderedDocument document)
    {
        ViewModel.Sections.Clear();
        foreach (var heading in document.Headings)
            ViewModel.Sections.Add(new(heading));
        ContentsHint.Visibility = ViewModel.Sections.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void ContentsList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not SectionItem section || ViewModel.IsBusy)
            return;
        await RunAsync(async () =>
        {
            if (ViewModel.IsEditing)
            {
                var previousBreak = System.Text.RegularExpressions.Regex.Matches(SourceEditor.Text, @"\r\n|\r|\n")
                    .Take(section.Heading.Line).LastOrDefault();
                var start = previousBreak is null ? 0 : previousBreak.Index + previousBreak.Length;
                SourceEditor.Select(Math.Min(start, SourceEditor.Text.Length), 0);
                SourceEditor.Focus(FocusState.Programmatic);
                ViewModel.Status = $"Section: {section.Text}";
            }
            else if (viewerReady)
            {
                await Preview.CoreWebView2.ExecuteScriptAsync(PreviewScript.Scroll(section.Heading.Id));
                ViewModel.Status = $"Section: {section.Text}";
            }
        });
    }

    private void NavigatePreview(RenderedDocument rendered, string path, string? root = null)
    {
        if (!viewerReady)
            throw new InvalidOperationException("The Markdown preview isn't available. Check that Microsoft Edge WebView2 Runtime is installed, then restart MarkDowner.");
        var html = ReaderPage.Preview(rendered, root ?? documentRoot, path, ActualTheme == ElementTheme.Dark,
            themeSettings?.HighContrast == true, ViewModel.LeftAlignPreview, ActiveReaderScheme);
        if (Encoding.UTF8.GetByteCount(html) > 1_900_000)
            throw new IOException("This document is too large for the preview (approximately 2 MB of rendered HTML). It has not been changed.");
        trustedPreviewAddress = "data:text/html;charset=utf-8;base64," +
            Convert.ToBase64String(Encoding.UTF8.GetBytes(html));
        previewNavigationId = 0;
        previewLoaded = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Preview.CoreWebView2.Navigate(trustedPreviewAddress);
    }

    private async void Preview_NavigationStarting(CoreWebView2 sender, CoreWebView2NavigationStartingEventArgs args)
    {
        if (args.Uri == trustedPreviewAddress)
        {
            previewNavigationId = args.NavigationId;
            return;
        }
        if (args.Uri == "about:blank")
            return;
        args.Cancel = true;
        await FollowLinkAsync(args.Uri);
    }

    private async void Preview_NewWindowRequested(CoreWebView2 sender, CoreWebView2NewWindowRequestedEventArgs args)
    {
        args.Handled = true;
        await FollowLinkAsync(args.Uri);
    }

    private Task FollowLinkAsync(string address) => RunAsync(async () =>
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri))
            throw new IOException("The document contains an invalid link.");
        if (uri.Host == ReaderPage.Host)
        {
            var relative = Uri.UnescapeDataString(uri.AbsolutePath).TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
            var path = DocumentStore.ResolveInsideRoot(documentRoot, relative);
            if (currentFile is not null && path.Equals(currentFile.Path, StringComparison.OrdinalIgnoreCase))
            {
                await Preview.CoreWebView2.ExecuteScriptAsync(PreviewScript.Scroll(Uri.UnescapeDataString(uri.Fragment.TrimStart('#'))));
            }
            else if (await ConfirmUnsavedAsync())
            {
                await OpenDocumentAsync(path, droppedFiles is null ? ViewModel.RootPath : null);
                if (droppedFiles is not null && !droppedFiles.Any(n => n.Path.Equals(path, StringComparison.OrdinalIgnoreCase)))
                {
                    droppedFiles = [.. droppedFiles, new(Path.GetFileName(path), path, false, [])];
                    ViewModel.SetFiles(droppedFiles, FileFilter.Text);
                    SelectCurrentFile();
                }
                pendingAnchor = Uri.UnescapeDataString(uri.Fragment.TrimStart('#'));
            }
        }
        else if (uri.Scheme is "http" or "https")
        {
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot, RequestedTheme = ActualTheme, Title = "Open in your browser?",
                Content = uri.AbsoluteUri, PrimaryButtonText = "Open link", CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Close
            };
            if (await dialog.ShowAsync() == ContentDialogResult.Primary && !await Windows.System.Launcher.LaunchUriAsync(uri))
                throw new IOException("Windows couldn't open that link.");
        }
        else
            throw new IOException("Only links to Markdown in this folder or HTTP/HTTPS websites are supported.");
    });

    private async void Preview_NavigationCompleted(CoreWebView2 sender, CoreWebView2NavigationCompletedEventArgs args)
    {
        if (args.NavigationId != previewNavigationId)
            return;
        previewLoaded?.TrySetResult(args.IsSuccess);
        if (!args.IsSuccess)
            ShowError("Preview couldn't load", args.WebErrorStatus.ToString());
        else if (pendingAnchor is { Length: > 0 } anchor)
        {
            pendingAnchor = null;
            await RunAsync(async () => await sender.ExecuteScriptAsync(PreviewScript.Scroll(anchor)));
        }
    }

    private nint KeyboardShortcut(int code, nint key, nint flags)
    {
        static bool IsDown(VirtualKey key) => (GetKeyState((int)key) & 0x8000) != 0;
        const long keyReleased = 1L << 31;
        const long keyRepeated = 1L << 30;
        if (code == 0 && key == (nint)VirtualKey.E && ((long)flags & keyReleased) == 0 &&
            ViewModel.HasDocument && !ViewModel.IsBusy && !closingDialog &&
            IsDown(VirtualKey.Control) && !IsDown(VirtualKey.Shift) && !IsDown(VirtualKey.Menu) &&
            !IsDown(VirtualKey.LeftWindows) && !IsDown(VirtualKey.RightWindows))
        {
            if (((long)flags & keyRepeated) != 0 ||
                DispatcherQueue.TryEnqueue(async () => await ToggleEditAsync()))
                return 1;
        }
        return CallNextHookEx(keyboardHook, code, key, flags);
    }

    private void Window_Closed(object sender, WindowEventArgs args)
    {
        if (keyboardHook != 0 && !UnhookWindowsHookEx(keyboardHook))
            System.Diagnostics.Trace.TraceError("Couldn't remove the document keyboard hook: {0}", Marshal.GetLastWin32Error());
        keyboardHook = 0;
        GC.KeepAlive(keyboardHookProcedure);
    }

    private delegate nint KeyboardHookProcedure(int code, nint key, nint flags);

    [DllImport("user32.dll", EntryPoint = "SetWindowsHookExW", SetLastError = true)]
    private static extern nint SetWindowsHookEx(int type, KeyboardHookProcedure callback, nint module, uint threadId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(nint hook);

    [DllImport("user32.dll")]
    private static extern nint CallNextHookEx(nint hook, int code, nint key, nint flags);

    [DllImport("user32.dll")]
    private static extern short GetKeyState(int key);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    private void Preview_WebResourceRequested(CoreWebView2 sender, CoreWebView2WebResourceRequestedEventArgs args)
    {
        try
        {
            var uri = new Uri(args.Request.Uri);
            if (uri.Host != ReaderPage.Host)
                throw new IOException("Remote images are disabled for privacy.");
            var relative = Uri.UnescapeDataString(uri.AbsolutePath).TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
            var path = DocumentStore.ResolveInsideRoot(documentRoot, relative);
            var type = Path.GetExtension(path).ToLowerInvariant() switch
            {
                ".png" => "image/png", ".jpg" or ".jpeg" => "image/jpeg",
                ".gif" => "image/gif", ".webp" => "image/webp", ".svg" => "image/svg+xml",
                _ => throw new IOException("Unsupported image format.")
            };
            if (new FileInfo(path).Length > 20_000_000)
                throw new IOException("Images larger than 20 MB are not loaded.");
            var stream = new MemoryStream(File.ReadAllBytes(path));
            args.Response = sender.Environment.CreateWebResourceResponse(stream.AsRandomAccessStream(), 200, "OK", $"Content-Type: {type}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            args.Response = sender.Environment.CreateWebResourceResponse(null, 403, "Blocked", "");
            ShowError("An image couldn't be loaded", ex.Message);
        }
    }

    private void Explorer_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.ShowExplorer = !ViewModel.ShowExplorer;
        UpdatePaneWidths();
    }

    private void Contents_Click(object sender, RoutedEventArgs e) => UpdatePaneWidths();

    private async void PreviewAlignment_Click(object sender, RoutedEventArgs e) =>
        await RunAsync(async () =>
        {
            if (viewerReady && currentFile is not null && !ViewModel.IsEditing)
                await Preview.CoreWebView2.ExecuteScriptAsync(PreviewScript.Alignment(ViewModel.LeftAlignPreview));
        });

    private void UpdatePaneWidths()
    {
        ExplorerColumn.Width = new GridLength(ViewModel.ShowExplorer ? (ActualWidth < 1000 ? 216 : 264) : 0);
        ContentsColumn.Width = new GridLength(ViewModel.ShowContents ? (ActualWidth < 1000 ? 180 : 236) : 0);
    }

    internal Task SetReaderSchemeAsync(ReaderScheme scheme) => RunAsync(async () =>
    {
        preferences.Save(scheme);
        ActiveReaderScheme = scheme;
        if (viewerReady && ViewModel.HasDocument && !ViewModel.IsEditing)
            await Preview.CoreWebView2.ExecuteScriptAsync(PreviewScript.Scheme(scheme));
    });

    internal void ToggleTheme()
    {
        if (ViewModel.IsBusy)
            return;
        if (App.Window.Content is FrameworkElement root)
            root.RequestedTheme = ActualTheme == ElementTheme.Dark ? ElementTheme.Light : ElementTheme.Dark;
    }

    private async void Page_ActualThemeChanged(FrameworkElement sender, object args)
    {
        if (currentFile is not null && viewerReady && !ViewModel.IsEditing)
            await RunAsync(() =>
            {
                NavigatePreview(MarkdownDocument.Render(ViewModel.SourceText), currentFile.Path);
                return Task.CompletedTask;
            });
    }

    private void ThemeSettings_Changed(ThemeSettings sender, object args) =>
        DispatcherQueue.TryEnqueue(() => Page_ActualThemeChanged(this, args));

    private async void Open_Accelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        await OpenFolderAsync();
    }

    private async void Save_Accelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        await RunAsync(SaveDocumentAsync);
    }

    private async void Edit_Accelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        await ToggleEditAsync();
    }

    private void Bold_Accelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (ViewModel.IsEditing)
        {
            args.Handled = true;
            Format("bold");
        }
    }

    private void Italic_Accelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (ViewModel.IsEditing)
        {
            args.Handled = true;
            Format("italic");
        }
    }
}
