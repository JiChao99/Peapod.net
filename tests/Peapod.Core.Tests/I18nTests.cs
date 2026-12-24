using Peapod.Core;
using Xunit;

namespace Peapod.Core.Tests;

public class I18nTests
{
    [Fact]
    public void Tr_ReturnsLocalizedText()
    {
        Assert.Equal("开始任务", I18n.Tr("zh", "ui.start"));
        Assert.Equal("Start task", I18n.Tr("en", "ui.start"));
    }

    [Fact]
    public void Tr_FallsBackToChineseForUnknownLanguage()
    {
        Assert.Equal(I18n.Tr("zh", "ui.start"), I18n.Tr("fr", "ui.start"));
    }

    [Fact]
    public void Tr_ReturnsKeyWhenMissingEverywhere()
        => Assert.Equal("no.such.key", I18n.Tr("zh", "no.such.key"));

    [Fact]
    public void Tr_FormatsArguments()
    {
        Assert.Equal("主页面：URL 无效", I18n.Tr("zh", "err.primaryURL", "URL 无效"));
        Assert.Equal("Page 3", I18n.Tr("en", "ui.page.n", 3));
        Assert.Equal("页面 3", I18n.Tr("zh", "ui.page.n", 3));
    }

    [Fact]
    public void Tr_IndexedArgumentsMatchGoSemantics()
    {
        // Go: "在 %[2]s 输入 “%[1]s”"，参数为 (value, selector)
        Assert.Equal("在 搜索框 输入 “你好”", I18n.Tr("zh", "op.input", "你好", "搜索框"));
        Assert.Equal("Type “hi” into search", I18n.Tr("en", "op.input", "hi", "search"));
    }

    [Fact]
    public void AllCatalogsDefineTheSameKeys()
    {
        Dictionary<string, string>? Catalog(string field) =>
            typeof(I18n).GetField(field, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
                .GetValue(null) as Dictionary<string, string>;
        var zh = Catalog("Zh");
        Assert.NotNull(zh);
        foreach (var field in new[] { "En", "ZhHant", "Ja" })
        {
            var other = Catalog(field);
            Assert.NotNull(other);
            var missing = zh!.Keys.Where(k => !other!.ContainsKey(k)).ToList();
            var extra = other!.Keys.Where(k => !zh!.ContainsKey(k)).ToList();
            Assert.Empty(missing);
            Assert.Empty(extra);
        }
    }

    [Fact]
    public void Tr_NormalizesLanguageAliasesAndTranslatesAllLocales()
    {
        Assert.Equal("zh-Hant", I18n.Normalize("zh-TW"));
        Assert.Equal("zh-Hant", I18n.Normalize("zh_Hant"));
        Assert.Equal("zh", I18n.Normalize("zh-Hans"));
        Assert.Equal("ja", I18n.Normalize("ja-JP"));
        Assert.Equal("en", I18n.Normalize("en-US"));
        Assert.Equal(string.Empty, I18n.Normalize("fr"));

        var traditional = I18n.Tr("zh-TW", "ui.start");
        var japanese = I18n.Tr("ja", "ui.start");
        Assert.Equal("開始任務", traditional);
        Assert.Equal("タスクを開始", japanese);
        Assert.NotEqual(traditional, I18n.Tr("zh", "ui.start"));
        Assert.Equal("English", I18n.LanguageLabel("en"));
        Assert.Equal("繁體中文", I18n.LanguageLabel("zh-TW"));
        Assert.Equal("日本語", I18n.LanguageLabel("ja"));
    }

    [Fact]
    public void NewTranslationsFormatArgumentsIncludingIndexedPlaceholders()
    {
        var hantInput = I18n.Tr("zh-Hant", "op.input", "你好", "搜尋框");
        Assert.Contains("搜尋框", hantInput);
        Assert.Contains("你好", hantInput);
        Assert.True(hantInput.IndexOf("搜尋框", StringComparison.Ordinal) < hantInput.IndexOf("你好", StringComparison.Ordinal));
        var jaInput = I18n.Tr("ja", "op.input", "こんにちは", "検索");
        Assert.Contains("検索", jaInput);
        Assert.Contains("こんにちは", jaInput);
        Assert.Contains("2", I18n.Tr("zh-Hant", "notice.replayFailedMany", 2));
        Assert.Contains("2", I18n.Tr("ja", "notice.replayFailedMany", 2));
        Assert.Contains("1", I18n.Tr("zh-Hant", "err.pageCount"));
        Assert.Contains("10", I18n.Tr("ja", "err.pageCount"));
    }

    [Fact]
    public void UaPresetLabelsExistInBothCatalogs()
    {
        foreach (var (key, _) in UserAgents.Presets)
        {
            var zhLabel = I18n.Tr("zh", "ui.ua." + key);
            var enLabel = I18n.Tr("en", "ui.ua." + key);
            Assert.NotEqual("ui.ua." + key, zhLabel);
            Assert.NotEqual("ui.ua." + key, enLabel);
        }
    }
}
