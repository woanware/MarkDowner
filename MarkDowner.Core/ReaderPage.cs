using System.Net;

namespace MarkDowner.Core;

public static class ReaderPage
{
    public const string Host = "markdowner.local";

    internal static string Build(string content, string title, bool dark, bool highContrast,
        bool leftAligned, ReaderScheme scheme, string? previewBase = null)
    {
        var resources = previewBase is null ? "img-src data:; base-uri 'none'" : $"img-src https://{Host} data:; base-uri https://{Host}";
        var baseTag = previewBase is null ? "" : $"<base href=\"{WebUtility.HtmlEncode(previewBase)}\">";
        const string contrast = "--paper:Canvas;--text:CanvasText;--muted:CanvasText;--line:CanvasText;--soft:Canvas;--accent:LinkText";
        const string lightPalette = "color-scheme:light;--paper:#ffffff;--text:#282830;--muted:#72727d;--line:#e6e6ec;--soft:#f5f5f8;--accent:#4b61b8";
        var palette = highContrast
            ? $"color-scheme:light dark;{contrast}"
            : dark
                ? "color-scheme:dark;--paper:#202020;--text:#e8e8e8;--muted:#a9a9ad;--line:#39393c;--soft:#29292c;--accent:#a9bfff"
                : lightPalette;

        return $$"""
            <!doctype html>
            <html lang="en" data-scheme="{{scheme}}"><head><meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'; {{resources}}; form-action 'none'">
            {{baseTag}}
            <title>{{WebUtility.HtmlEncode(title)}}</title>
            <style>
            :root { {{palette}} }
            @media (forced-colors:none) { {{(highContrast ? "" : SchemeRules(dark))}} }
            * { box-sizing:border-box }
            html { scroll-padding-top:32px; background:var(--paper); color:var(--text) }
            body { max-width:860px; padding:24px 44px 100px; margin:auto; font:16px/1.85 "Segoe UI Variable","Segoe UI",sans-serif; overflow-wrap:anywhere }
            body.left-aligned { margin-left:0 }
            nav details { border-bottom:1px solid var(--line); padding-bottom:1em; margin-bottom:1.5em }
            nav summary { color:var(--heading,inherit); font-weight:600; cursor:pointer }
            h1,h2,h3,h4,h5,h6 { color:var(--heading,inherit); line-height:1.35; font-weight:650; letter-spacing:-.025em; scroll-margin-top:32px }
            h1 { font-size:2.4em; margin:.4em 0 .7em }
            h2 { font-size:1.6em; margin:1.9em 0 .65em; padding-bottom:.4em; border-bottom:1px solid var(--line) }
            h3 { font-size:1.2em; margin:1.6em 0 .6em }
            p { margin:0 0 1.1em } a { color:var(--accent); text-underline-offset:3px }
            a:hover { text-decoration-thickness:2px }
            code,pre { font-family:"Cascadia Code",Consolas,monospace; font-size:.88em }
            code { color:var(--code,inherit); background:var(--soft); border-radius:4px; padding:.2em .4em }
            pre { background:var(--soft); border:1px solid var(--line); padding:20px; border-radius:8px; overflow-x:auto; line-height:1.65 }
            pre code { padding:0; color:inherit; background:none; font-size:inherit }
            blockquote { margin:1.5em 0; border-left:3px solid var(--quote-edge,var(--accent)); padding:12px 22px; background:var(--quote-fill,var(--soft)); color:var(--quote-text,var(--muted)); border-radius:0 6px 6px 0 }
            blockquote strong { color:var(--quote-edge,inherit) }
            blockquote p:last-child { margin:0 } li { padding-left:.2em; margin:.3em 0 }
            li::marker { color:var(--heading,inherit) }
            ul,ol { padding-left:1.6em } hr { border:0; border-top:1px solid var(--line); margin:2em 0 }
            table { border-collapse:collapse; display:block; overflow-x:auto; max-width:100%; margin:1.5em 0; font-size:.92em }
            th,td { border:1px solid var(--line); padding:10px 16px; text-align:left }
            th { color:var(--heading,inherit); background:var(--soft); font-weight:600 }
            img { max-width:100%; height:auto; border-radius:6px }
            input[type=checkbox] { accent-color:var(--accent) }
            ::selection { background:Highlight; color:HighlightText }
            :focus-visible { outline:2px solid var(--accent); outline-offset:4px }
            @media(max-width:600px) { body { padding:18px 24px 70px } h1 { font-size:2em } }
            @media(forced-colors:active) { :root { {{contrast}} } }
            @media print {
                :root { {{lightPalette}}; print-color-adjust:exact }
                {{(highContrast ? "" : SchemeRules(false))}}
                body { max-width:none; margin:0; padding:0; font-size:11pt; line-height:1.55 }
                h1,h2,h3,h4,h5,h6 { break-after:avoid }
                pre { white-space:pre-wrap; overflow:visible }
                table { display:table; width:100%; overflow:visible }
                thead { display:table-header-group }
                tr,img { break-inside:avoid }
            }
            </style></head><body class="{{(leftAligned ? "left-aligned" : "")}}"><main>{{content}}</main></body></html>
            """;
    }

    private static string SchemeRules(bool dark) => dark
        ? """
          [data-scheme=Graphite] { --heading:#d1bee9;--accent:#c5a5ff;--code:#e9bad6;--quote-edge:#67ddd7;--quote-fill:#203232;--quote-text:var(--text) }
          [data-scheme=Ocean] { --heading:#a6d9fc;--accent:#7edee3;--code:#b9c9ff;--quote-edge:#89b9ff;--quote-fill:#202e40;--quote-text:var(--text) }
          [data-scheme=Amber] { --heading:#f1ca93;--accent:#ffb094;--code:#f1d996;--quote-edge:#e8bc79;--quote-fill:#362d23;--quote-text:var(--text) }
          [data-scheme=Forest] { --heading:#a6dda9;--accent:#70dfb5;--code:#ddcf99;--quote-edge:#b2d887;--quote-fill:#213329;--quote-text:var(--text) }
          [data-scheme=Rose] { --heading:#f3b2c4;--accent:#ffa2be;--code:#edc4aa;--quote-edge:#e7aacb;--quote-fill:#392830;--quote-text:var(--text) }
          [data-scheme=Iris] { --heading:#c5bafa;--accent:#b6baff;--code:#a9d8e9;--quote-edge:#c6a9f5;--quote-fill:#2e293e;--quote-text:var(--text) }
          """
        : """
          [data-scheme=Graphite] { --heading:#59456e;--accent:#7042a4;--code:#823b66;--quote-edge:#17655f;--quote-fill:#e6f4f1;--quote-text:var(--text) }
          [data-scheme=Ocean] { --heading:#225874;--accent:#00646e;--code:#464f88;--quote-edge:#345f91;--quote-fill:#e9f1fb;--quote-text:var(--text) }
          [data-scheme=Amber] { --heading:#745024;--accent:#933e26;--code:#755517;--quote-edge:#795a23;--quote-fill:#f8efdf;--quote-text:var(--text) }
          [data-scheme=Forest] { --heading:#305c38;--accent:#166248;--code:#685922;--quote-edge:#465c2e;--quote-fill:#e9f2e7;--quote-text:var(--text) }
          [data-scheme=Rose] { --heading:#803c53;--accent:#963253;--code:#86462f;--quote-edge:#873d65;--quote-fill:#faeaf0;--quote-text:var(--text) }
          [data-scheme=Iris] { --heading:#51427f;--accent:#4b4695;--code:#285f74;--quote-edge:#664488;--quote-fill:#f0ebf9;--quote-text:var(--text) }
          """;

    public static string Preview(RenderedDocument document, string root, string path, bool dark, bool highContrast,
        bool leftAligned, ReaderScheme scheme)
    {
        var relative = Path.GetRelativePath(root, path);
        var segments = relative.Split(Path.DirectorySeparatorChar).Select(Uri.EscapeDataString);
        return Build(document.Html, Path.GetFileName(path), dark, highContrast, leftAligned, scheme,
            $"https://{Host}/{string.Join("/", segments)}");
    }
}
