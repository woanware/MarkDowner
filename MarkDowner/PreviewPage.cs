using System.Net;
using System.Text.Json;
using MarkDowner.Core;

namespace MarkDowner;

internal static class PreviewPage
{
    public const string Host = "markdowner.local";

    public static string Build(RenderedDocument document, string root, string path, bool dark, bool highContrast, bool leftAligned)
    {
        var relative = Path.GetRelativePath(root, path);
        var segments = relative.Split(Path.DirectorySeparatorChar).Select(Uri.EscapeDataString);
        var baseUri = $"https://{Host}/{string.Join("/", segments)}";
        var palette = highContrast
            ? "color-scheme:light dark;--paper:Canvas;--text:CanvasText;--muted:CanvasText;--line:CanvasText;--soft:Canvas;--accent:LinkText"
            : dark
                ? "color-scheme:dark;--paper:#202020;--text:#e8e8e8;--muted:#a9a9ad;--line:#39393c;--soft:#29292c;--accent:#a9bfff"
                : "color-scheme:light;--paper:#ffffff;--text:#282830;--muted:#72727d;--line:#e6e6ec;--soft:#f5f5f8;--accent:#4b61b8";

        return $$"""
            <!doctype html>
            <html lang="en"><head><meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'; img-src https://{{Host}} data:; base-uri https://{{Host}}; form-action 'none'">
            <base href="{{WebUtility.HtmlEncode(baseUri)}}">
            <title>{{WebUtility.HtmlEncode(Path.GetFileName(path))}}</title>
            <style>
            :root { {{palette}} }
            * { box-sizing:border-box }
            html { scroll-padding-top:32px; background:var(--paper); color:var(--text) }
            body { max-width:860px; padding:24px 44px 100px; margin:auto; font:16px/1.85 "Segoe UI Variable","Segoe UI",sans-serif; overflow-wrap:anywhere }
            body.left-aligned { margin-left:0 }
            h1,h2,h3,h4,h5,h6 { line-height:1.35; font-weight:650; letter-spacing:-.025em; scroll-margin-top:32px }
            h1 { font-size:2.4em; margin:.4em 0 .7em }
            h2 { font-size:1.6em; margin:1.9em 0 .65em; padding-bottom:.4em; border-bottom:1px solid var(--line) }
            h3 { font-size:1.2em; margin:1.6em 0 .6em }
            p { margin:0 0 1.1em } a { color:var(--accent); text-underline-offset:3px }
            a:hover { text-decoration-thickness:2px }
            code,pre { font-family:"Cascadia Code",Consolas,monospace; font-size:.88em }
            code { background:var(--soft); border-radius:4px; padding:.2em .4em }
            pre { background:var(--soft); border:1px solid var(--line); padding:20px; border-radius:8px; overflow-x:auto; line-height:1.65 }
            pre code { padding:0; background:none; font-size:inherit }
            blockquote { margin:1.5em 0; border-left:3px solid var(--accent); padding:12px 22px; background:var(--soft); color:var(--muted); border-radius:0 6px 6px 0 }
            blockquote p:last-child { margin:0 } li { padding-left:.2em; margin:.3em 0 }
            ul,ol { padding-left:1.6em } hr { border:0; border-top:1px solid var(--line); margin:2em 0 }
            table { border-collapse:collapse; display:block; overflow-x:auto; max-width:100%; margin:1.5em 0; font-size:.92em }
            th,td { border:1px solid var(--line); padding:10px 16px; text-align:left }
            th { background:var(--soft); font-weight:600 }
            img { max-width:100%; height:auto; border-radius:6px }
            input[type=checkbox] { accent-color:var(--accent) }
            ::selection { background:Highlight; color:HighlightText }
            :focus-visible { outline:2px solid var(--accent); outline-offset:4px }
            @media(max-width:600px) { body { padding:18px 24px 70px } h1 { font-size:2em } }
            @media(forced-colors:active) { :root { --paper:Canvas;--text:CanvasText;--muted:CanvasText;--line:CanvasText;--soft:Canvas;--accent:LinkText } }
            </style></head><body class="{{(leftAligned ? "left-aligned" : "")}}"><main>{{document.Html}}</main></body></html>
            """;
    }

    public static string AlignmentScript(bool leftAligned) =>
        $"document.body.classList.toggle('left-aligned', {(leftAligned ? "true" : "false")})";

    public static string ScrollScript(string id) =>
        $"document.getElementById({JsonSerializer.Serialize(id)})?.scrollIntoView({{block:'start'}})";
}
