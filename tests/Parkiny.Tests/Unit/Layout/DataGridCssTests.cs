using System.Text.RegularExpressions;

namespace Parkiny.Tests.Unit.Layout;

/// <summary>
/// P-0202: the shared data grid stretches to the page and never gets a scroll box of its own (the page scrolls), and
/// below 900 px the same markup becomes stacked cards. Reads wwwroot/css/app.css from the repository.
/// </summary>
public sealed class DataGridCssTests
{
    private static string Css()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var file = Path.Combine(dir.FullName, "src", "Parkiny.Client", "wwwroot", "css", "app.css");
            if (File.Exists(file))
            {
                return File.ReadAllText(file);
            }
        }

        throw new FileNotFoundException("app.css not found above " + AppContext.BaseDirectory);
    }

    private static string Block(string css, string selector)
    {
        var match = Regex.Match(css, Regex.Escape(selector) + @"\s*\{(?<body>[^}]*)\}");
        Assert.True(match.Success, selector + " has no rule");
        return match.Groups["body"].Value;
    }

    [Fact]
    public void Only_the_view_toggle_is_pushed_right_in_a_list_head_so_group_headings_stay_left()
    {
        var css = Css();

        Assert.Contains(".list-head > .view-toggle:only-child { margin-left: auto; }", css);
        Assert.DoesNotContain(".list-head > :only-child", css);
    }

    [Fact]
    public void The_grid_is_full_width_and_has_no_inner_scroll_box()
    {
        var css = Css();
        var wrap = Block(css, ".grid-wrap");
        var grid = Block(css, ".data-grid");

        Assert.Contains("width: 100%", wrap);
        Assert.Contains("width: 100%", grid);
        Assert.DoesNotMatch(@"overflow(-x|-y)?\s*:\s*(auto|scroll)", wrap + grid);
        Assert.DoesNotContain("max-height", wrap + grid);
        Assert.DoesNotContain(".grid-scroll", css);
    }

    [Fact]
    public void Below_900_px_the_grid_turns_into_stacked_cards()
    {
        var css = Css();
        var start = css.IndexOf("@media (max-width: 900px)", css.IndexOf(".data-grid {", StringComparison.Ordinal), StringComparison.Ordinal);

        Assert.True(start > 0);
        var media = css[start..];
        Assert.Contains(".data-grid tr", media);
        Assert.Contains("display: block", media);
        Assert.Contains("attr(data-label)", media);
    }
}
