using WindowParakeet.Core.Text;

namespace WindowParakeet.Tests.Text;

// Expected results come from MacParakeet's TextProcessingPipelineTests so both apps clean text the same way.
public class TextPipelineTests
{
    private static readonly TextSnippet Return = new("return", "return", Action: KeyAction.Return);
    private static readonly TextSnippet PressReturn = new("press return", "return", Action: KeyAction.Return);
    private static readonly CustomWord Kubernetes = new("kubernetes", "Kubernetes");

    private static string Clean(string text, CustomWord[]? words = null, TextSnippet[]? snippets = null, TextPipelineOptions? options = null) =>
        TextPipeline.Process(text, words ?? [], snippets ?? [], options).Text;

    [Theory]
    [InlineData("", "")]
    [InlineData("   ", "")]
    [InlineData("Hello world", "Hello world")]
    [InlineData("I um think we should ship it", "I think we should ship it")]
    [InlineData("Um, I think we should ship it", "I think we should ship it")]
    [InlineData("I think, um, we should ship it", "I think, we should ship it")]
    [InlineData("Hello. Um, we should ship it", "Hello. we should ship it")]
    [InlineData("Hello.\nUm, we should ship it", "Hello.\nwe should ship it")]
    [InlineData("Uh, I think we should ship it", "I think we should ship it")]
    [InlineData("huh summer", "Huh summer")]
    [InlineData("hello   world", "Hello world")]
    [InlineData("hello , world . great !", "Hello, world. great!")]
    [InlineData("Hello, \n\n world", "Hello,\n\nworld")]
    [InlineData("are you coming question mark.", "Are you coming?")]
    [InlineData("ship it exclamation point", "Ship it!")]
    [InlineData("say literal question mark please", "Say question mark please")]
    public void CleansText(string input, string expected) => Assert.Equal(expected, Clean(input));

    [Theory]
    [InlineData("um, dois, três", "Um, dois, três")]
    [InlineData("treffe dich um drei", "Treffe dich um drei")]
    public void KeepsUmWhenItIsARealWord(string input, string expected) =>
        Assert.Equal(expected, Clean(input, options: new(RemoveUm: false)));

    [Theory]
    [InlineData("Hello world.", "hello world")]
    [InlineData("Stop now?!", "stop now")]
    [InlineData("API endpoint.", "API endpoint")]
    [InlineData("MacParakeet works.", "MacParakeet works")]
    [InlineData("I am ready.", "I am ready")]
    [InlineData("I've got this.", "I've got this")]
    [InlineData("In progress.", "in progress")]
    [InlineData("kubernetes-based deployment.", "Kubernetes-based deployment")]
    [InlineData("kubernetes(cluster) setup.", "Kubernetes(cluster) setup")]
    public void InlineStyle(string input, string expected) =>
        Assert.Equal(expected, Clean(input, [Kubernetes], options: new(InsertionStyle.Inline)));

    [Fact]
    public void RunsTheWholePipeline()
    {
        var result = TextPipeline.Process("uh kubernetes is great my signature", [Kubernetes],
            [new TextSnippet("my signature", "Best regards, David")]);
        Assert.Equal("Kubernetes is great Best regards, David", result.Text);
        Assert.Single(result.UsedSnippets);
    }

    [Theory]
    [InlineData("C++", "C++ (c++), XC++ C++17 C++_", "$1 ($1), XC++ C++17 C++_")]
    [InlineData("C#", "C# c# XC# C#2", "$1 $1 XC# C#2")]
    [InlineData(".NET", ".NET .net x.NET .NETwork", "$1 $1 x.NET .NETwork")]
    [InlineData("café", "CAFÉ caféteria xcafé", "$1 caféteria xcafé")]
    [InlineData("cap", "cap caṕ cap‍ cap‿ cap٢", "$1 caṕ cap‍ cap‿ cap٢")]
    public void SnippetsMatchWholeTokensAndInsertLiterally(string trigger, string input, string expected) =>
        Assert.Equal(expected, TextPipeline.ExpandSnippets(input, [new TextSnippet(trigger, "$1")]).Text);

    [Fact]
    public void LongestTriggerWins() =>
        Assert.Equal("Send to LONG", Clean("send to my address block", snippets:
            [new("my address", "SHORT"), new("my address block", "LONG")]));

    [Fact]
    public void BlankOrDisabledEntriesDoNothing() =>
        Assert.Equal("This is a test, go to google", Clean("this is a test, go to google",
            [new("test", "TEST", false), new("", "x")], [new("", "x"), new("google", "x", false)]));

    [Fact]
    public void NewParagraphSnippetSurvivesPunctuation()
    {
        var text = Clean("Please review the attached. New paragraph. Let me know.", snippets: [new("new paragraph", "\n\n")]);
        Assert.Contains("\n\n", text);
        Assert.DoesNotContain("..", text);
    }

    [Theory]
    [InlineData("hello world return.", "Hello world", true)]
    [InlineData("git status press uh return", "Git status", true)]
    [InlineData("git status press return,", "Git status", true)]
    [InlineData("press return and then return", "Press return and then", true)]
    [InlineData("return", "", true)]
    [InlineData("press return to continue", "Press return to continue", false)]
    [InlineData("hello pre-return", "Hello pre-return", false)]
    public void TrailingActions(string input, string expected, bool pressesReturn)
    {
        var result = TextPipeline.Process(input, [], [Return, PressReturn]);
        Assert.Equal(expected, result.Text);
        Assert.Equal(pressesReturn ? KeyAction.Return : null, result.PostPasteAction);
    }

    [Theory]
    [InlineData("wörtlich Fragezeichen", "Fragezeichen")]
    [InlineData("vamos signo de interrogación", "vamos?")]
    [InlineData("c'est fait point d'exclamation", "c'est fait!")]
    [InlineData("你好问号", "你好？")]
    [InlineData("请问号码是多少", "请问号码是多少")]
    [InlineData("hello, question mark", "hello?")]
    [InlineData("hello question mark!", "hello?")]
    public void SpokenPunctuationInManyLanguages(string input, string expected) =>
        Assert.Equal(expected, SpokenPunctuation.Apply(input));

    [Fact]
    public void UserSnippetBeatsBuiltInPunctuation() =>
        Assert.Equal("Use the [Q]", Clean("use the question mark", snippets: [new("question mark", "[Q]")]));
}
