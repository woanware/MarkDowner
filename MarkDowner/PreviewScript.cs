using System.Text.Json;
using MarkDowner.Core;

namespace MarkDowner;

internal static class PreviewScript
{
    public static string Scheme(ReaderScheme scheme) => $"document.documentElement.dataset.scheme = '{scheme}'";

    public static string Alignment(bool leftAligned) =>
        $"document.body.classList.toggle('left-aligned', {(leftAligned ? "true" : "false")})";

    public static string Scroll(string id) =>
        $"document.getElementById({JsonSerializer.Serialize(id)})?.scrollIntoView({{block:'start'}})";
}
