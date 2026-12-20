using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ClassroomAi.Core.Feedback;
using ClassroomAi.Core.Translation;
using ClassroomAi.Llm;

namespace ClassroomAi.Tests;

internal static partial class Program
{
    private static async Task RunTutorPipelineTests()
    {
        const TranslationDirection zh = TranslationDirection.EnglishToChinese;
        const TranslationDirection en = TranslationDirection.ChineseToEnglish;
        Equal("1. 测量。\r\n\r\n  2. 记录。", TranslationTextCleaner.CleanModelOutput("1. Measure.\r\n\r\n  2. Record.",
            "1. 测 量。\r\n\r\n  2. 记 录。", zh), "CJK cleaning must preserve layout");
        Equal("测量\n\n\t记录", TranslationTextCleaner.NormalizeSourceForDirection("测 量\n\n\t记 录", en), "Chinese input layout");
        var rules = new RuleBasedGrammarFeedbackService(GrammarRuleMode.StrictHighPrecision);
        foreach (var (src, expected) in new[]
        {
            ("Rarely I have heard that.", "Rarely have I heard that."),
            ("Seldom we have met.", "Seldom have we met."),
            ("Do you know when does the train leave?", "Do you know when the train leaves?"),
            ("Can you tell me where does the bus stop?", "Can you tell me where the bus stops?"),
            ("Could you tell me how much does it cost?", "Could you tell me how much it costs?"),
            ("I wonder where did he go.", "I wonder where he went."),
            ("When does the bus stop?", "When does the bus stop?"),
            ("Do you know what does the most damage?", "Do you know what does the most damage?"),
            ("I know how rarely we have met.", "I know how rarely we have met."),
            ("Seldom have we met.", "Seldom have we met."),
            ("Comparing with his sister, he is much taller.", "Compared with his sister, he is much taller."),
            ("Comparing this book with that one, I prefer the first.", "Comparing this book with that one, I prefer the first."),
            ("Beijing, that is the capital of China, has a long history.", "Beijing, which is the capital of China, has a long history."),
            ("My sister, that lives in Beijing, is a teacher.", "My sister, who lives in Beijing, is a teacher."),
            ("However, that is true, I think.", "However, that is true, I think."),
            ("It is high time that we take action to protect the environment.", "It is high time that we took action to protect the environment."),
            ("It is high time that we took action to protect the environment.", "It is high time that we took action to protect the environment."),
            ("Only when he returned home he realized he had lost his key.", "Only when he returned home did he realize he had lost his key."),
            ("Only when he returned home did he realize he had lost his key.", "Only when he returned home did he realize he had lost his key."),
            ("Neither he nor I are interested in chess.", "Neither he nor I am interested in chess."),
            ("Neither Tom nor his brothers are interested in video games.", "Neither Tom nor his brothers are interested in video games."),
            ("If she had studied harder, she would pass the exam last month.", "If she had studied harder, she would have passed the exam last month."),
            ("If she had studied harder, she would be happy now.", "If she had studied harder, she would be happy now."),
            ("How a wonderful movie it is!", "What a wonderful movie it is!"),
            ("How wonderful a movie it is!", "How wonderful a movie it is!"),
            ("She said she will come the next day.", "She said she would come the next day."),
            ("That is the reason because he was late for class.", "That is the reason why he was late for class."),
            ("If he will come or not is still unknown.", "Whether he will come or not is still unknown."),
            ("I find that very difficult to learn French well.", "I find it very difficult to learn French well."),
            ("I like to play piano music.", "I like to play piano music."),
            ("They entered into a long discussion.", "They entered into a long discussion.")
        }) Equal(expected, (await rules.ReviewAsync(new GrammarFeedbackRequest(src, ""), default)).CorrectedText, src);

        void Check(string src, string proposal, int count, string expected = null)
        {
            var edits = GrammarSentenceEdits.Align(src, proposal);
            Equal(count, edits.Count, src + " => " + proposal);
            Equal(expected ?? (count == 0 ? src : proposal), GrammarCorrectionValidator.Apply(src, edits), "reconstruction");
            True(edits.All(e => e.Length > 0 && e.SuggestedFragment.Length > 0 && e.Explanation.Length > 0), "usable explanations");
        }
        Check("She go home and they walks.", "She goes home and they walk.", 2);
        Check("I like tea and he like tea.", "I like tea and he likes tea.", 1);
        Check("Do you know when does the train leave?", "Do you know when the train leaves?", 2);
        Check("Do you know when does the train leave?", "Do you know when the train leave?", 0);
        Check("Can you tell me where does the bus stop?", "Where does the bus stop?", 0);
        Check("Rarely I have seen it.", "Rarely have I seen it.", 1);
        Check("My brother didn’t brought his lunch.", "My brother didn't bring his lunch.", 1, "My brother didn’t bring his lunch.");
        Check("I didn’t buy 2.5 kg.", "I bought 25 kg.", 0);
        Check("I need 5 kg.", "I need 5 g.", 0);
        Check("My speaking English helps her learn.", "My spoken English helps her learn.", 0);
        Check("I like rice.", "I hate rice.", 0);
        Check("She go with Tom.", "She goes with Bob.", 0);
        Check("They want play.", "They want to play.", 1);
        Check("We discussed about it.", "We discussed it.", 1);
        Check("She buyed two ticket and took the train yesterday.", "She bought two tickets and took the train yesterday.", 2);
        Check("If it will rain tomorrow, we will stay at home.", "If it rains tomorrow, we will stay at home.", 1);
        Check("This apple is more big than that one.", "This apple is bigger than that one.", 1);
        Check("I want more water.", "I want water.", 0);
        Check("I know a boy who father is a famous doctor.", "I know a boy whose father is a famous doctor.", 1);
        Check("I went swimming with my cousin.", "I will go swimming with my cousin.", 1);
        Check("I went swimming with my cousin.", "I am going swimming with my cousin.", 1);
        Check("He runs as faster as his elder brother.", "He runs as fast as his elder brother.", 1);
        Check("He is enough old to go to school alone.", "He is old enough to go to school alone.", 1);
        Check("She said she will come the next day.", "She said she would come the next day.", 1);
        Check("I wish I can fly across the ocean like a bird.", "I wish I could fly across the ocean like a bird.", 1);
        Check("That is the reason because he was late for class.", "That is the reason why he was late for class.", 1);
        Check("If he will come or not is still unknown.", "Whether he will come or not is still unknown.", 1);
        Check("I find that very difficult to learn French well.", "I find it very difficult to learn French well.", 1);
        Check("It was so a hot day that nobody went outside.", "It was such a hot day that nobody went outside.", 1);
        Check("She is very taller than her younger sister.", "She is much taller than her younger sister.", 1);
        Check("Can you borrow me your English dictionary?", "Can you lend me your English dictionary?", 1);
        Check("He eated lunch and seen a movie.", "He ate lunch and saw a movie.", 2);
        Check("We saw two mouse.", "We saw two mice.", 1);
        Equal("拼写", GrammarSentenceEdits.Align("I recieved your message.", "I received your message.")[0].Category, "spelling category");
        Equal("主谓一致", GrammarSentenceEdits.Align("The keys is missing.", "The keys are missing.")[0].Category, "be-verb agreement category");
        True(GrammarSentenceEdits.Align("We discussed about it.", "We discussed it.")[0].Explanation.Contains("及物"), "explain transitivity");
        var adverbFix = LocalEnglishTutorService.SanitizeSmallModelCorrection(
            new GrammarCorrection(7, 5, "quick", "quickly", "单复数", ""), "He ran quick.");
        Equal("语法", adverbFix.Category, "adverb derivation must not be mislabeled as spelling");
        True(!adverbFix.Explanation.Contains("拼写"), "adverb derivation must not claim spelling error");
        var longSource = string.Concat(Enumerable.Repeat("He go. The temperature is 2.5 degrees. ", 18));
        var parts = TutorTextSegments.Split(longSource, 320).ToList();
        Equal(longSource, string.Concat(parts), "lossless split");
        True(parts.Count > 1 && parts.All(s => s.Length <= 320), "bounded sentences");
        True(!LocalHunyuanTranslationService.BuildGlossaryBlock("看见他的背影", en).Contains("Father"), "literal sense");
        True(LocalHunyuanTranslationService.BuildGlossaryBlock("读《背影》", en).Contains("Father"), "title sense");
        foreach (var (src, ok, dir) in new[] {
            ("The speed increases from 6 m/s to 9 m/s.", "速度从 6 米/秒增加到 9 米/秒。", zh),
            ("The room is 5 meters wide.", "房间宽 5 米。", zh),
            ("等待3秒。", "Wait 3 seconds.", en),
            ("Use x = 2y - 1.", "使用 x = 2y − 1。", zh),
            ("The train travels at 120 km/h while the outside temperature drops to -5 °C.", "火车以 120 公里/小时的速度行驶，而室外温度降至零下 5 摄氏度。", zh),
            ("The train travels at 120 km/h while the outside temperature drops to -5 °C.", "火车以每小时 120 公里的速度行驶，而室外温度降至零下 5 度。", zh),
            ("Students need not memorize the entire table, but they must not forget the safety rules.", "学生不必背诵整张表，但绝不能忘记安全规则。", zh) })
            True(TranslationReview.FindIssue(src, ok, dir) == null, "accept equivalent units/operators: " + ok);
        foreach (var (src, wrong) in new[] { ("Length: 2.5 cm", "长度为25厘米"), ("It is 5 kg.", "它重5克。"),
            ("Do not heat it.", "请加热。"), ("Not all passed.", "没有人通过。"), ("Use x = 2y + 1.", "使用x = 2y - 1。"),
            ("We need 1,200 mL.", "我们需要1,200升。"), ("You need not go.", "你不许去。") })
            True(TranslationReview.FindIssue(src, wrong, zh) != null, "reject " + wrong);
        var calls = new List<string>();
        var translation = await TranslationReview.TranslateAsync("1. Measure 2.5 cm.\r\n\r\n  - Stop!", zh,
            (chunk, context, issue, token) => {
                calls.Add(chunk);
                return Task.FromResult(chunk == "Stop!" ? "停！" : issue == null ? "测量25厘米。" : "测量2.5厘米。");
            }, default);
        Equal("1. 测量2.5厘米。\r\n\r\n  - 停！", translation, "list restoration");
        Equal(3, calls.Count, "retry only the failing item");
        try
        {
            await TranslationReview.TranslateAsync("Measure 2.5 cm.", zh, (_, _, _, _) => Task.FromResult("测量25厘米。"), default);
            throw new Exception("invalid translation must fall through");
        }
        catch (TranslationIncompleteException) { }
    }
}
