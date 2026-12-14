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
    public void BothCatalogsDefineTheSameKeys()
    {
        var zh = typeof(I18n).GetField("Zh", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
            .GetValue(null) as Dictionary<string, string>;
        var en = typeof(I18n).GetField("En", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
            .GetValue(null) as Dictionary<string, string>;
        Assert.NotNull(zh);
        Assert.NotNull(en);
        var missingInEn = zh!.Keys.Where(k => !en!.ContainsKey(k)).ToList();
        var missingInZh = en!.Keys.Where(k => !zh!.ContainsKey(k)).ToList();
        Assert.Empty(missingInEn);
        Assert.Empty(missingInZh);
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
