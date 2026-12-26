using ClassroomAi.Core.Translation;
using ClassroomAi.Core.Speech;
using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Feedback;
using ClassroomAi.Core.Resources;
using ClassroomAi.Core.Safety;
using ClassroomAi.Onnx;
using ClassroomAi.Sherpa;
using ClassroomAi.SystemSpeech;
using ClassroomAi.Llm;
using ClassroomAi.Windows;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ClassroomAi.Tests;

internal static partial class Program
{
    private static async Task<int> Main(string[] args)
    {
        try
        {
            if (args.Length == 4 && args[0] == "--offline-tutor-smoke")
            {
                await RunInstalledOfflineTutorSmokeAsync(args[1], args[2], args[3]);
                return 0;
            }
            if (args.Length == 3 && args[0] == "--tts-model-smoke")
            {
                await RunOfflineSpeechModelSmokeAsync(args[1], args[2]);
                return 0;
            }
            if (args.Contains("--tts-only"))
            {
                RunKokoroPhonemizerTests();
                RunOfflineSpeechOptionsTests();
                await RunSpeechSynthesisFallbackTest();
                await RunSpeechDiagnosticsTests();
                Console.WriteLine("Offline speech regression checks passed.");
                return 0;
            }
            if (args.Length == 4 && args[0] == "--tutor-eval")
                return await EvaluateTutorAsync(args[1], args[2], args[3]);
            if (args.Length == 4 && args[0] == "--translator-eval")
                return await EvaluateTranslatorAsync(args[1], args[2], args[3], useMarian: false);
            if (args.Length == 4 && args[0] == "--marian-eval")
                return await EvaluateTranslatorAsync(args[1], args[2], args[3], useMarian: true);
            int gpuBenchIdx = Array.IndexOf(args, "--gpu-benchmark");
            if (gpuBenchIdx >= 0)
            {
                string benchRoot = (gpuBenchIdx + 1 < args.Length && !args[gpuBenchIdx + 1].StartsWith("--", StringComparison.Ordinal))
                    ? args[gpuBenchIdx + 1]
                    : null;
                await RunGpuVsCpuBenchmarkAsync(benchRoot);
                return 0;
            }
            if (args.Contains("--k12-stage2-probe"))
            {
                await RunK12Stage2DirectProbeAsync(null);
                return 0;
            }
            if (args.Contains("--grammar-audit"))
            {
                if (args.Length != 3 || args[0] != "--grammar-audit")
                    throw new ArgumentException("Expected --grammar-audit <Tutor directory> <report.csv>.");
                await RunGrammarAuditAsync(args[1], args[2]);
                return 0;
            }
            int k12AuditIndex = Array.IndexOf(args, "--k12-model-audit");
            if (k12AuditIndex >= 0)
            {
                string modelRootArg = (k12AuditIndex + 1 < args.Length && !args[k12AuditIndex + 1].StartsWith("--", StringComparison.Ordinal))
                    ? args[k12AuditIndex + 1] : null;
                int marianIdx = Array.IndexOf(args, "--marian-dir");
                string marianArg = (marianIdx >= 0 && marianIdx + 1 < args.Length) ? args[marianIdx + 1] : null;
                int k12ReportIdx = Array.IndexOf(args, "--k12-report");
                string k12ReportArg = (k12ReportIdx >= 0 && k12ReportIdx + 1 < args.Length) ? args[k12ReportIdx + 1] : null;
                await RunK12FullModelAuditAsync(modelRootArg, marianArg, k12ReportArg);
                return 0;
            }
            int localGrammarIndex = Array.IndexOf(args, "--local-grammar-model");
            if (localGrammarIndex >= 0)
            {
                if (localGrammarIndex + 1 >= args.Length)
                    throw new ArgumentException("Missing directory argument after --local-grammar-model.");
                int reportIndex = Array.IndexOf(args, "--local-grammar-report");
                if (reportIndex >= 0 && reportIndex + 1 >= args.Length)
                    throw new ArgumentException("Missing file path argument after --local-grammar-report.");
                await RunLocalGrammarVerificationTests(args[localGrammarIndex + 1], reportIndex >= 0 ? args[reportIndex + 1] : null);
                return 0;
            }
            if (args.Contains("--protocol-only"))
            {
                await RunOnlineProtocolTests();
                return 0;
            }
            await RunTutorPipelineTests();
            if (args.Contains("--grammar-only"))
            {
                int reportIndex = Array.IndexOf(args, "--grammar-report");
                RunGrammarAccuracyTests(reportIndex >= 0 && reportIndex + 1 < args.Length ? args[reportIndex + 1] : null);
                RunPronunciationScoreBoundaryTests();
                Console.WriteLine("Grammar accuracy checks passed.");
                return 0;
            }
            RunCoreTests();
            RunPlanBUpgradeTests();
            RunKokoroPhonemizerTests();
            RunOfflineSpeechOptionsTests();
            await RunGrammarAndOnlineFallbackTests();
            await RunOnlineProtocolTests();
            RunK12SafetyGuardTests();
            await RunPronunciationEngineTests();
            await RunHybridFallbackTests();
            await RunAudioQualityTests();
            await RunSpeechSynthesisFallbackTest();
            await RunSpeechDiagnosticsTests();
            await RunSystemSpeechDisposalTest();
            await RunSystemSpeechCancellationRaceTest();
            await RunCancellationTest();
            await RunMissingModelTest();
            RunTutorModelSelectionTests();
            RunLlamaAcceleratorUnitTests();
            await RunLlmBindingAndMissingModelTest();
            RunHunyuanTranslatorUnitTests();
            RunTranslationAndErrorSentenceRegressionTests();
            RunGrammarAccuracyTests();
            RunPronunciationScoreBoundaryTests();

            string modelDirectory = GetModelDirectory(args);
            if (modelDirectory != null)
                await RunModelSmokeTest(modelDirectory);
            else
                Console.WriteLine("MARIAN_MODEL_SMOKE status=SKIP reason=model_directory_argument_not_supplied");

            string[] fullModelSmokeArguments = GetFullModelSmokeArguments(args);
            if (fullModelSmokeArguments != null)
                await RunFullModelSmokeTest(fullModelSmokeArguments[0], fullModelSmokeArguments[1]);
            else
                Console.WriteLine("ASR_ALIGNMENT_TUTOR_SMOKE status=SKIP reason=model_root_and_wav_arguments_not_supplied");

            if (Array.Exists(args, a => string.Equals(a, "--pronunciation-calibrate", StringComparison.OrdinalIgnoreCase)))
                await RunPronunciationCalibrationAsync();

            Console.WriteLine("Classroom AI module checks passed.");
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
    }

    private static void RunHunyuanTranslatorUnitTests()
    {
        // 1. Glossary terminology intervention triggers cleanly on Chinese classics
        string promptClassic = LocalHunyuanTranslationService.BuildHunyuanPrompt(
            "《世说新语》二则：谢太傅寒雪日内集。", TranslationDirection.ChineseToEnglish);
        True(promptClassic.Contains("参考下面的翻译：") &&
             promptClassic.Contains("Shishuo Xinyu") &&
             promptClassic.Contains("Grand Tutor Xie"),
            "HY-MT prompt did not inject K12 classics terminology for Shishuo Xinyu / Xie An.");

        // 2. Plain sentence without glossary terms uses clean native HY-MT template
        string promptPlain = LocalHunyuanTranslationService.BuildHunyuanPrompt(
            "Good morning, everyone!", TranslationDirection.EnglishToChinese);
        True(!promptPlain.Contains("参考下面的翻译：") && promptPlain.Contains("翻译为中文"),
            "Plain EN->ZH HY-MT prompt unexpectedly injected glossary block.");

        // 3. Long multi-paragraph courseware splits cleanly without truncation
        string longSlide = string.Join("\n", Enumerable.Repeat(
            "谢太傅寒雪日内集，与儿女讲论文义。俄而雪骤，公欣然曰：“白雪纷纷何所似？”", 10));
        List<string> chunks = LocalHunyuanTranslationService.SplitIntoChunks(longSlide, maxCharsPerChunk: 120);
        True(chunks.Count >= 3 && chunks.All(c => c.Length <= 140),
            $"Expected multi-chunk split for long slide, got {chunks.Count} chunks.");

        // 3b. Single long paragraph split across sentences joins without inserting hard line breaks mid-paragraph
        string longSinglePara = string.Concat(Enumerable.Repeat(
            "First sentence here is quite detailed for testing. ", 6)).Trim();
        var paraChunks = LocalHunyuanTranslationService.SplitIntoParagraphChunks(longSinglePara, maxCharsPerChunk: 120);
        True(paraChunks.Count >= 2 && paraChunks[0].StartsNewParagraph && paraChunks.Skip(1).All(c => !c.StartsNewParagraph),
            "Long single paragraph continuation slices should not mark StartsNewParagraph.");
        string joinedEn = LocalHunyuanTranslationService.JoinTranslatedChunks(
            new[] { ("Sentence one.", true), ("Sentence two.", false), ("Next paragraph.", true) },
            TranslationDirection.ChineseToEnglish);
        Equal("Sentence one. Sentence two.\nNext paragraph.", joinedEn,
            "Same-paragraph English chunks should join with space, new paragraph with newline.");
        string joinedZh = LocalHunyuanTranslationService.JoinTranslatedChunks(
            new[] { ("第一句。", true), ("第二句。", false), ("第二段。", true) },
            TranslationDirection.EnglishToChinese);
        Equal("第一句。第二句。\n第二段。", joinedZh,
            "Same-paragraph Chinese chunks should join directly without inserting newline.");

        // 3c. Short multi-line input preserves each explicit newline paragraph as its own chunk
        var twoLineChunks = LocalHunyuanTranslationService.SplitIntoParagraphChunks(
            "第一句很短。\n第二句也很短。", maxCharsPerChunk: 240);
        True(twoLineChunks.Count == 2 && twoLineChunks[0].StartsNewParagraph && twoLineChunks[1].StartsNewParagraph,
            "Short newline-delimited paragraphs must remain separate chunks so HY-MT preserves line breaks.");

        // 3d. GrammarSentenceEdits guards: filter optional comma/help-to/ASR-period, allow compound split + adjacent edit
        True(GrammarSentenceEdits.Align(
            "I agree that computers are helpful but people should not live through them.",
            "I agree that computers are helpful, but people should not live through them.").Count == 0,
            "Optional comma before 'but' must be filtered as stylistic.");
        True(GrammarSentenceEdits.Align(
            "It helps us to understand our personal relationships better.",
            "It helps us understand our personal relationships better.").Count == 0,
            "Optional 'to' deletion after 'help' must be filtered as stylistic.");
        True(GrammarSentenceEdits.Align(
            "I went to the park yesterday",
            "I went to the park yesterday.").Count == 0,
            "Appending trailing period to unpunctuated ASR transcript must be ignored.");
        var splitEdits = GrammarSentenceEdits.Align(
            "By the way, NewZealand have a cool weather.",
            "By the way, New Zealand has cool weather.");
        True(splitEdits.Count > 0 && GrammarCorrectionValidator.Apply("By the way, NewZealand have a cool weather.", splitEdits) ==
            "By the way, New Zealand has cool weather.",
            "Compound proper noun split adjacent to verb/article fix must align cleanly.");

        // 3e. Gate false-reject regressions (valid Gemma rewrites previously killed by overly rigid gates)
        foreach (var (src, prop, expected) in new[] {
            ("However, he was the gentlest man I have never known.",
             "However, he was the gentlest man I have ever known.",
             "However, he was the gentlest man I have ever known."),
            ("I learned early in life that I had to be more patient and little aggressive.",
             "I learned early in life that I had to be more patient and less aggressive.",
             "I learned early in life that I had to be more patient and less aggressive."),
            ("My school has a unique reputation for their friendliness and the quality of education",
             "My school has a unique reputation for its friendliness and the quality of education",
             "My school has a unique reputation for its friendliness and the quality of education"),
            ("I think that any type of trip is exciting but also have their frustrating moments.",
             "I think that any type of trip is exciting but also has its frustrating moments.",
             "I think that any type of trip is exciting but also has its frustrating moments."),
            ("However, despite the useful of these implications, people should pay attention that Facebook and Twitter could affect their social life by avoid using it most of the time",
             "However, despite the usefulness of these implications, people should pay attention that Facebook and Twitter could affect their social life by avoiding using them most of the time.",
             "However, despite the usefulness of these implications, people should pay attention that Facebook and Twitter could affect their social life by avoiding using them most of the time"),
            ("In conclusion, holidays are very suitable for people in order to heal their problems and stressful life conditions",
             "In conclusion, holidays are very suitable for people to heal their problems and stressful life conditions.",
             "In conclusion, holidays are very suitable for people to heal their problems and stressful life conditions"),
            ("Nothing is impossible in life but not doubt it is not easy to find sincere friends.",
             "Nothing is impossible in life but it is not easy to find sincere friends.",
             "Nothing is impossible in life but it is not easy to find sincere friends."),
            ("In spite of this, summer is a very good moment to enjoy little things life gives us.",
             "In spite of this, summer is a very good time to enjoy little things life gives us.",
             "In spite of this, summer is a very good time to enjoy little things life gives us."),
            ("She started to take consciousness although she couldn't remember.",
             "She started to regain consciousness although she couldn't remember.",
             "She started to regain consciousness although she couldn't remember."),
            ("Different experts had talked about this question and there are so several opinions",
             "Different experts had talked about this question and there are so many opinions.",
             "Different experts had talked about this question and there are so many opinions"),
            ("One upon a time there was a tiger who lives in a forest.",
             "Once upon a time there was a tiger who lived in a forest.",
             "Once upon a time there was a tiger who lived in a forest.")
        })
        {
            var gEdits = GrammarSentenceEdits.Align(src, prop);
            True(gEdits.Count > 0, "Gate must not false-reject valid Gemma rewrite: " + src);
            Equal(expected, GrammarCorrectionValidator.Apply(src, gEdits), "Gate reconstruction mismatch: " + src);
        }

        // 4. Missing directory returns null cleanly
        True(LocalHunyuanTranslationService.FindModelFile(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))) == null,
            "FindModelFile should return null for nonexistent directory.");

        // 5. Idempotent DisposeAsync + ObjectDisposedException guard after disposal
        string tempDir = Path.Combine(Path.GetTempPath(), "hymt-dispose-" + Guid.NewGuid().ToString("N"));
        using (var svc = new LocalHunyuanTranslationService(tempDir))
        {
            svc.DisposeAsync().GetAwaiter().GetResult();
            svc.DisposeAsync().GetAwaiter().GetResult();
            bool threwDisposed = false;
            try
            {
                svc.TranslateAsync(new TranslationRequest("Hello world", TranslationDirection.EnglishToChinese), CancellationToken.None)
                    .GetAwaiter().GetResult();
            }
            catch (ObjectDisposedException)
            {
                threwDisposed = true;
            }
            True(threwDisposed, "LocalHunyuanTranslationService should throw ObjectDisposedException after DisposeAsync.");
        }
    }

    private static void RunTranslationAndErrorSentenceRegressionTests()
    {
        // 1. Mixed Chinese-English classroom sentences should never fall into an Ambiguous/Unknown dead-zone
        Equal(TranslationDirection.ChineseToEnglish, LanguageDirectionDetector.Detect("我今天学习 English"),
            "Mixed Chinese sentence with single English word should detect ChineseToEnglish.");
        Equal(TranslationDirection.ChineseToEnglish, LanguageDirectionDetector.Detect("求 sin(x) 的最大值"),
            "Chinese math prompt with formula should detect ChineseToEnglish.");
        Equal(TranslationDirection.ChineseToEnglish, LanguageDirectionDetector.Detect("这是AI课堂"),
            "Chinese sentence with short acronym should detect ChineseToEnglish.");
        Equal(TranslationDirection.ChineseToEnglish, LanguageDirectionDetector.Detect("我想学 English and math"),
            "Mixed Chinese frame with English subject words must detect ChineseToEnglish.");
        Equal(TranslationDirection.ChineseToEnglish, LanguageDirectionDetector.Detect("我爱吃 apple banana"),
            "Mixed Chinese sentence with two English nouns must detect ChineseToEnglish (never Unknown).");
        Equal(TranslationDirection.ChineseToEnglish, LanguageDirectionDetector.Detect("AI你好"),
            "Short mixed Chinese/English input with CJK majority must detect ChineseToEnglish (never Unknown).");
        Equal(TranslationDirection.EnglishToChinese, LanguageDirectionDetector.Detect("I love eating 火锅 and dumplings."),
            "Mostly English sentence with embedded Chinese term should detect EnglishToChinese.");
        Equal(TranslationDirection.EnglishToChinese, LanguageDirectionDetector.Detect("I eat 苹果"),
            "Tie broken by leading Latin script should detect EnglishToChinese.");

        // 1b. Mixed Chinese/English segmented TTS splitter + SAPI speed mapping
        var mixedRuns = LanguageRoutingSpeechSynthesisService.SplitIntoLanguageRuns("Good job! 你真棒！Try again.");
        Equal(3, mixedRuns.Count, "Mixed sentence should split into 3 alternating EN/ZH/EN speech runs.");
        True(!mixedRuns[0].IsChinese && mixedRuns[1].IsChinese && !mixedRuns[2].IsChinese,
            "Expected EN -> ZH -> EN run alternation.");
        Equal(-3, ClassroomAi.SystemSpeech.SystemSpeechSynthesisOptions.MapSpeedToSapiRate(0.78f), "0.78x slow demo should map to SAPI rate -3.");
        Equal(0, ClassroomAi.SystemSpeech.SystemSpeechSynthesisOptions.MapSpeedToSapiRate(1.0f), "1.0x speed should map to SAPI rate 0.");
        Equal(3, ClassroomAi.SystemSpeech.SystemSpeechSynthesisOptions.MapSpeedToSapiRate(1.25f), "1.25x speed should map to SAPI rate +3.");

        // 1c. Pronunciation G2P fallback IPA lookup when TTS/en lexicon directory is missing
        var fallbackG2p = new EnglishPronunciationG2p(
            optionalLexiconDirectory: Path.Combine(Path.GetTempPath(), "nonexistent-tts-dir-" + Guid.NewGuid().ToString("N")),
            primaryModelDirectory: null,
            fallbackIpaLookup: w => w.Equals("pronunciation", StringComparison.OrdinalIgnoreCase)
                ? "prəˌnʌnsiˈeɪʃən"
                : null);
        var pronPh = fallbackG2p.ConvertWord("pronunciation");
        True(pronPh.Contains("eɪ") && pronPh.Contains("ʃ") && pronPh.Contains("ʌ"),
            $"Expected fallback IPA G2P for 'pronunciation' without TTS/en dir, got: {string.Join(" ", pronPh)}");

        // 2. Untranslated gibberish echo detector
        True(TranslationTextCleaner.IsLikelyUntranslatedEcho(
                "asdfghjkl qwerty zxcvbn", "asdfghjkl qwerty zxcvbn", TranslationDirection.EnglishToChinese),
            "Multi-word untranslated gibberish echo should be flagged.");
        True(!TranslationTextCleaner.IsLikelyUntranslatedEcho(
                "iPhone", "iPhone", TranslationDirection.EnglishToChinese),
            "Single short brand token should not be flagged as gibberish echo.");
        True(!TranslationTextCleaner.IsLikelyUntranslatedEcho(
                "Hello world", "你好，世界", TranslationDirection.EnglishToChinese),
            "Normal Chinese translation should not be flagged as echo.");

        // 3. K12 error-sentence rules
        var rules = new RuleBasedGrammarFeedbackService();
        (string src, string expected)[] errorCases =
        {
            ("I very like English.", "I like English very much."),
            ("Although it rained, but we still went out.", "Although it rained, we still went out."),
            ("Because it rained, so I stayed at home.", "Because it rained, I stayed at home."),
            ("I very happy today.", "I am very happy today."),
            ("He has 10 years old.", "He is 10 years old."),
            ("Where you are going?", "Where are you going?"),
            ("She do not likes apples.", "She does not like apples."),
            ("I am agree with you.", "I agree with you."),
            ("He is know my name.", "He knows my name."),
            ("I have an book.", "I have a book."),
            ("She studies at an university.", "She studies at a university."),
            ("This is an useful tool.", "This is a useful tool."),
            ("I enjoy to read books.", "I enjoy reading books."),
            ("She finished to write her homework.", "She finished writing her homework."),
            ("This book is gooder than that one.", "This book is better than that one."),
            ("His score is badder today.", "His score is worse today."),
        };
        foreach (var (src, expected) in errorCases)
        {
            GrammarFeedbackResult res = rules.ReviewAsync(new GrammarFeedbackRequest(src, ""), CancellationToken.None).GetAwaiter().GetResult();
            True(res.Corrections.Count > 0 && res.CorrectedText == expected,
                $"Rule check failed for '{src}': got '{res.CorrectedText}', expected '{expected}'.");
        }

        // 4. Zero false positives on valid sentences
        string[] validCases =
        {
            "Can you tell me where the library is?",
            "I find it very good.",
            "It makes you very happy.",
            "Where are you going?",
            "He is 10 years old.",
            "I like English very much.",
            "Although it rained, we still went out.",
            "Because it rained, I stayed at home.",
            "Wait for an hour.",
            "He is an honest boy.",
            "Take an umbrella with you.",
            "He is an NBA player.",
            "She bought an MP3 player.",
            "I need help with my homework.",
            "I need sleep.",
            "My birthday is on May 5th.",
            "The game started on the morning of June 1st.",
            "We are on summer vacation.",
            "I am still tired from yesterday.",
            "I have lived here since last year.",
            "I am talking about last weekend.",
            "It is read by many students.",
            "I wish you very good luck.",
        };
        foreach (string valid in validCases)
        {
            GrammarFeedbackResult res = rules.ReviewAsync(new GrammarFeedbackRequest(valid, ""), CancellationToken.None).GetAwaiter().GetResult();
            Equal(0, res.Corrections.Count, $"False positive on valid sentence '{valid}' -> '{res.CorrectedText}'.");
        }

        // 5. Model false-positive & narrowing guards
        string indirectQ = "Can you tell me where the library is?";
        True(GrammarCorrectionValidator.LocateAndNormalize(
                indirectQ, -1, 0, "the library is", "is the library", "语序", "疑问句语序") == null,
            "Must reject model inversion of valid embedded indirect question.");

        string becauseSo = "Because it rained, so I stayed at home.";
        True(GrammarCorrectionValidator.LocateAndNormalize(
                becauseSo, -1, 0, "so", "therefore", "连词", "改为therefore") == null,
            "Must reject replacing 'so' with 'therefore' inside 'Because ..., so ...'.");

        string shortAgree = "I am agree with you.";
        GrammarCorrection narrowedAgree = GrammarCorrectionValidator.LocateAndNormalize(
            shortAgree, 0, shortAgree.Length, shortAgree, "I agree with you.", "动词用法", "agree不能加am");
        True(narrowedAgree != null && narrowedAgree.OriginalFragment == "am agree" && narrowedAgree.SuggestedFragment == "agree",
            $"Expected narrowed span 'am agree' -> 'agree', got '{narrowedAgree?.OriginalFragment}' -> '{narrowedAgree?.SuggestedFragment}'.");

        // 5b. Spoken elliptical greeting/expression false-positive guards
        string greeting = "Hello, nice to meet you.";
        True(GrammarCorrectionValidator.LocateAndNormalize(
                greeting, -1, 0, "nice to meet you", "it is nice to meet you", "语序", "需要主语和系动词 is") == null,
            "Must reject pedantic 'nice to meet you -> it is nice to meet you' false positive.");
        True(GrammarCorrectionValidator.LocateAndNormalize(
                greeting, 0, greeting.Length, greeting, "Hello, it is nice to meet you.", "语序", "补主语") == null,
            "Must reject whole-sentence narrowed 'nice -> it is nice' false positive on 'Hello, nice to meet you.'.");
        True(GrammarCorrectionValidator.LocateAndNormalize(
                "Glad to meet you!", -1, 0, "Glad to meet you", "I am glad to meet you", "语法", "补主语") == null,
            "Must reject pedantic 'Glad to meet you -> I am glad to meet you' false positive.");
        True(GrammarCorrectionValidator.LocateAndNormalize(
                "Sorry to bother you.", -1, 0, "Sorry to bother you", "I'm sorry to bother you", "语法", "补主语") == null,
            "Must reject pedantic 'Sorry to bother you -> I'm sorry to bother you' false positive.");
        True(GrammarCorrectionValidator.LocateAndNormalize(
                "Good to see you again.", -1, 0, "Good to see you", "It's good to see you", "语法", "补主语") == null,
            "Must reject pedantic 'Good to see you -> It's good to see you' false positive.");
        True(GrammarCorrectionValidator.LocateAndNormalize(
                "Sounds great!", -1, 0, "Sounds great", "That sounds great", "语法", "补主语") == null,
            "Must reject pedantic 'Sounds great -> That sounds great' false positive.");
        // Do not blindly suppress fragment completeness or weekday singular/plural fixes (exam accuracy first)
        True(GrammarCorrectionValidator.LocateAndNormalize(
                "In Beijing.", -1, 0, "In Beijing.", "I live in Beijing.", "语法", "原句缺少主谓结构") != null,
            "Fragment completeness feedback must not be silently swallowed by validator.");
        True(GrammarCorrectionValidator.LocateAndNormalize(
                "On Sunday.", -1, 0, "On Sunday.", "On Sundays.", "单复数", "每周日习惯用复数") != null,
            "Weekday plural feedback must not be silently swallowed by validator.");
        // Real preposition error on a fragment must NOT be rejected
        GrammarCorrection wrongPrepFragment = GrammarCorrectionValidator.LocateAndNormalize(
            "On Beijing.", -1, 0, "On Beijing", "In Beijing", "介词", "城市前用 in");
        True(wrongPrepFragment != null && wrongPrepFragment.SuggestedFragment == "In Beijing",
            "Genuine preposition error 'On Beijing.' -> 'In Beijing' must still be kept.");
        // Real missing-subject error must NOT be rejected
        GrammarCorrection missingItSunny = GrammarCorrectionValidator.LocateAndNormalize(
            "Is sunny today.", -1, 0, "Is sunny", "It is sunny", "语法", "缺少主语 It");
        True(missingItSunny != null && missingItSunny.SuggestedFragment == "It is sunny",
            "Genuine missing-subject error 'Is sunny today.' -> 'It is sunny' must still be kept.");

        // 5c. Standard spoken greeting/formula fast-path whitelist & strict error sensitivity
        string[] validFormulas =
        {
            "Hello, nice to meet you.",
            "Hi! Nice to meet you too.",
            "Good morning, how are you today?",
            "I'm fine, thank you.",
            "Thank you very much!",
            "Good to see you again."
        };
        foreach (string formula in validFormulas)
            True(GrammarCorrectionValidator.IsStandardSpokenFormula(formula),
                $"Expected standard spoken formula fast-path for '{formula}'.");

        string[] nonFormulas =
        {
            "Hello, nice to met you.",
            "How is you?",
            "Thank you very many.",
            "Good moring!",
            "Nice to meet your.",
            "Is sunny today.",
            "I like play basketball.",
            "Sounds cool!",
            "Long time no see.",
            "I wanna go."
        };
        foreach (string nonFormula in nonFormulas)
            True(!GrammarCorrectionValidator.IsStandardSpokenFormula(nonFormula),
                $"Mistake or non-formula '{nonFormula}' must NOT bypass full grammar review.");

        // 5d. StrictHighPrecision rule mode vs Full fallback mode + severity filtering + binary logit softmax math
        var strictRules = new RuleBasedGrammarFeedbackService(GrammarRuleMode.StrictHighPrecision);
        string[] contextualValidSentences =
        {
            "I know he went yesterday.",
            "I remember what happened last summer.",
            "I like to play piano music.",
            "I bought three banana smoothies.",
            "We joined two book festivals.",
            "I saw you very happy at the party.",
            "The shop is open on winter weekends.",
            "How many apple orchards are there?",
            "I need help with my homework.",
            "I need sleep.",
            "My birthday is on May 5th.",
            "We are on summer vacation."
        };
        foreach (string s in contextualValidSentences)
        {
            GrammarFeedbackResult sr = strictRules.ReviewAsync(new GrammarFeedbackRequest(s, ""), CancellationToken.None).GetAwaiter().GetResult();
            Equal(0, sr.Corrections.Count, $"StrictHighPrecision must not false-positive on '{s}', got '{sr.CorrectedText}'.");
        }
        GrammarFeedbackResult strictHard = strictRules.ReviewAsync(
            new GrammarFeedbackRequest("I am agree and she don't like gooder book.", ""), CancellationToken.None).GetAwaiter().GetResult();
        True(strictHard.Corrections.Count >= 3,
            $"StrictHighPrecision must still catch zero-ambiguity hard K12 errors, got {strictHard.Corrections.Count}: {strictHard.CorrectedText}");

        // Passive voice must NOT be miscorrected to progressive "-ing" by rule engine
        GrammarFeedbackResult passiveGuard = strictRules.ReviewAsync(
            new GrammarFeedbackRequest("The book was write by a famous writer.", ""), CancellationToken.None).GetAwaiter().GetResult();
        True(!passiveGuard.CorrectedText.Contains("was writing"),
            $"Passive voice must never be rewritten into progressive 'was writing', got: {passiveGuard.CorrectedText}");
        GrammarFeedbackResult fullPassiveGuard = rules.ReviewAsync(
            new GrammarFeedbackRequest("The book was write by a famous writer.", ""), CancellationToken.None).GetAwaiter().GetResult();
        True(!fullPassiveGuard.CorrectedText.Contains("was writing"),
            $"Full rule mode must also never rewrite 'was write by' into 'was writing', got: {fullPassiveGuard.CorrectedText}");
        // Bare transport preposition error "in train" -> "by train", without hitting "in train stations" or "in the train"
        GrammarFeedbackResult inTrainFix = strictRules.ReviewAsync(
            new GrammarFeedbackRequest("We went to Beijing in train.", ""), CancellationToken.None).GetAwaiter().GetResult();
        Equal("We went to Beijing by train.", inTrainFix.CorrectedText, "Expected 'in train' -> 'by train'.");
        GrammarFeedbackResult validTrainContext = strictRules.ReviewAsync(
            new GrammarFeedbackRequest("We met in train stations and sat in the train.", ""), CancellationToken.None).GetAwaiter().GetResult();
        Equal(0, validTrainContext.Corrections.Count, "Valid 'in train stations' / 'in the train' must not trigger.");

        // Zero-ambiguity Chinglish: "my speaking English" -> "my spoken English", while keeping "practice speaking English"
        GrammarFeedbackResult speakingEnglishFix = strictRules.ReviewAsync(
            new GrammarFeedbackRequest("I want to practice my speaking English.", ""), CancellationToken.None).GetAwaiter().GetResult();
        Equal("I want to practice my spoken English.", speakingEnglishFix.CorrectedText,
            "Expected 'my speaking English' -> 'my spoken English'.");
        GrammarFeedbackResult validSpeakingEnglish = strictRules.ReviewAsync(
            new GrammarFeedbackRequest("We can practice speaking English in our lessons.", ""), CancellationToken.None).GetAwaiter().GetResult();
        Equal(0, validSpeakingEnglish.Corrections.Count, "Valid 'practice speaking English' must not trigger.");

        // Exam-penalized informal slang contractions must be flagged in both StrictHighPrecision and Full modes
        GrammarFeedbackResult slangFix = strictRules.ReviewAsync(
            new GrammarFeedbackRequest("I wanna go and I am gonna try.", ""), CancellationToken.None).GetAwaiter().GetResult();
        Equal("I want to go and I am going to try.", slangFix.CorrectedText,
            "Expected exam-standard correction for informal wanna/gonna.");

        string promptWithNegationRule = TutorPromptPolicy.BuildSystemPrompt("everyday English", TutorDifficultyLevel.Intermediate, "Emma", false);
        True(promptWithNegationRule.Contains("won't") && promptWithNegationRule.Contains("positive or negative meaning"),
            "Tutor system prompt must instruct the tutor to respect negative/refusal meaning.");
        True(promptWithNegationRule.Contains("NEVER flatter") && promptWithNegationRule.Contains("real exams"),
            "Tutor system prompt must enforce exam-aligned honesty without flattery.");
        Equal(0.50, LocalEnglishTutorService.DefaultGrammarErrorProbabilityThreshold,
            "Logit confidence gate threshold must be neutral 0.50 (no high-threshold error suppression).");
        GrammarFeedbackResult goodInEnglishContext = strictRules.ReviewAsync(
            new GrammarFeedbackRequest("I am good in English class.", ""), CancellationToken.None).GetAwaiter().GetResult();
        Equal(0, goodInEnglishContext.Corrections.Count,
            "StrictHighPrecision must not false-positive on 'good in English class'.");
        GrammarFeedbackResult goodInEnglishErr = strictRules.ReviewAsync(
            new GrammarFeedbackRequest("She is good in English.", ""), CancellationToken.None).GetAwaiter().GetResult();
        Equal("She is good at English.", goodInEnglishErr.CorrectedText,
            "StrictHighPrecision must catch 'good in English' -> 'good at English'.");

        // Severity filter: reject explicit style/polish tags, keep 'error' and unlabeled corrections (never silently swallow real errors)
        True(GrammarCorrectionValidator.IsNonErrorSeverity("style"), "'style' must be treated as non-error severity.");
        True(GrammarCorrectionValidator.IsNonErrorSeverity("polish"), "'polish' must be treated as non-error severity.");
        True(GrammarCorrectionValidator.IsErrorSeverity("error"), "'error' must be accepted as an error severity.");
        string mixedSeverityJson = "{\"corrections\":[{\"original\":\"In Beijing.\",\"suggestion\":\"I live in Beijing.\",\"category\":\"语法\",\"severity\":\"style\",\"explanation\":\"口语简答补全\"},{\"original\":\"good in English\",\"suggestion\":\"good at English\",\"category\":\"介词\",\"severity\":\"error\",\"explanation\":\"固定搭配 good at\"}]}";
        IReadOnlyList<GrammarCorrection> filteredSeverity = OpenAiCompatibleGrammarFeedbackService.ParseCorrections(
            "In Beijing. She is good in English.", mixedSeverityJson);
        Equal(1, filteredSeverity.Count, "Severity='style' items must be filtered out while severity='error' items remain.");
        Equal("good at English", filteredSeverity[0].SuggestedFragment, "Expected real error item to remain after style filtering.");
        Equal(1, OpenAiCompatibleGrammarFeedbackService.ParseCorrections(
            "He don't like apples.", "{\"corrections\":[{\"original\":\"don't\",\"suggestion\":\"doesn't\",\"category\":\"主谓一致\",\"explanation\":\"主语为第三人称单数\"}]}").Count,
            "A real grammar correction without explicit severity must not be silently discarded.");
        Equal(0, OpenAiCompatibleGrammarFeedbackService.ParseCorrections(
            "He don't like apples.", "{\"corrections\":[{\"original\":\"don't\",\"suggestion\":\"doesn't\",\"category\":\"主谓一致\",\"severity\":\"style\",\"explanation\":\"润色\"}]}").Count,
            "A correction explicitly marked severity='style' must be filtered out.");
        Equal(1, OpenAiCompatibleGrammarFeedbackService.ParseCorrections(
            "He don't like apples.", "{\"corrections\":[{\"original\":\"don't\",\"suggestion\":\"doesn't\",\"category\":\"主谓一致\",\"severity\":\"error\",\"explanation\":\"主语为第三人称单数\"}]}").Count,
            "A correction explicitly marked severity='error' must remain accepted.");

        var localGrammarService = new LocalEnglishTutorService(new LocalTutorOptions(
            Path.Combine(Path.GetTempPath(), "local-grammar-parser-test")));
        try
        {
            var localParser = typeof(LocalEnglishTutorService).GetMethod(
                "ParseGrammarCorrections", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            True(localParser != null, "Local grammar correction parser reflection lookup");
            string[] localSeverityJson =
            {
                "{\"corrections\":[{\"original\":\"don't\",\"suggestion\":\"doesn't\",\"category\":\"主谓一致\",\"severity\":\"style\",\"explanation\":\"润色\"}]}",
                "{\"corrections\":[{\"original\":\"don't\",\"suggestion\":\"doesn't\",\"category\":\"主谓一致\",\"explanation\":\"主语为第三人称单数\"}]}",
                "{\"corrections\":[{\"original\":\"don't\",\"suggestion\":\"doesn't\",\"category\":\"主谓一致\",\"severity\":\"error\",\"explanation\":\"主语为第三人称单数\"}]}"
            };
            int[] expectedLocalCounts = { 0, 1, 1 };
            for (int i = 0; i < localSeverityJson.Length; i++)
            {
                var localParsed = (IReadOnlyList<GrammarCorrection>)localParser.Invoke(
                    localGrammarService, new object[] { "He don't like apples.", localSeverityJson[i] });
                Equal(expectedLocalCounts[i], localParsed.Count,
                    "Local grammar parser must filter explicit style tags while keeping real errors.");
            }
            const string source = "I have finished my homework yesterday.";
            const string truncated = "{\"corrections\":[{\"original\":\"have finished\",\"suggestion\":\"finished\",\"startIndex\":\"2\"}," +
                "{\"original\":\"yesterday\",\"suggestion\":\"today\",\"explanation\":\"Incomplete}]}";
            var recovered = (IReadOnlyList<GrammarCorrection>)localParser.Invoke(localGrammarService, new object[] { source, truncated });
            Equal(1, recovered.Count, "Only complete validated entries should survive a malformed response tail.");
            Equal("I finished my homework yesterday.", GrammarCorrectionValidator.Apply(source, recovered),
                "A broken second entry must not discard the valid past-tense correction.");
        }
        finally
        {
            localGrammarService.DisposeAsync().GetAwaiter().GetResult();
        }

        // Logit gate full-vocabulary softmax probability math
        float[] errHighLogits = { 0f, 12.0f, 2.0f, 1.0f };
        double pHigh = LocalEnglishTutorService.ComputeBinarySoftmaxProbability(errHighLogits, new[] { 1 }, new[] { 2, 3 });
        True(pHigh > 0.999, $"Expected high error probability > 0.999, got {pHigh:F5}");
        float[] okHighLogits = { 0f, 1.5f, 11.5f, 2.0f };
        double pLow = LocalEnglishTutorService.ComputeBinarySoftmaxProbability(okHighLogits, new[] { 1 }, new[] { 2, 3 });
        True(pLow < 0.001, $"Expected low error probability < 0.001, got {pLow:F5}");
        double pWithDominantUnrelatedToken = LocalEnglishTutorService.ComputeBinarySoftmaxProbability(
            new[] { 10f, 3f, 0f }, new[] { 1 }, new[] { 2 });
        True(pWithDominantUnrelatedToken < 0.001,
            $"Unrelated high-logit token must reduce full-vocabulary error mass, got {pWithDominantUnrelatedToken:F6}");
        double pFailOpen = LocalEnglishTutorService.ComputeBinarySoftmaxProbability(errHighLogits, Array.Empty<int>(), new[] { 2 });
        Equal(1.0, pFailOpen, "Empty verdict token list must fail-open to 1.0.");

        // 6. Small-LLM hallucination sanitizer
        var badSpell = new GrammarCorrection(0, 5, "aple", "apple", "单复数", "主语后面应该用复数形式 went。");
        GrammarCorrection cleanSpell = LocalEnglishTutorService.SanitizeSmallModelCorrection(badSpell);
        Equal("拼写", cleanSpell.Category, "Sanitizer should reclassify mislabeled spelling fix from 单复数 to 拼写.");
        True(cleanSpell.Explanation.Contains("拼写"), "Sanitizer should replace hallucinated explanation on spelling fix.");

        var badOrder = new GrammarCorrection(6, 7, "you are", "are you", "单复数", "现在进行时要加单复数。");
        GrammarCorrection cleanOrder = LocalEnglishTutorService.SanitizeSmallModelCorrection(badOrder);
        Equal("语序", cleanOrder.Category, "Sanitizer should reclassify mislabeled word-order swap to 语序.");
        True(!cleanOrder.Explanation.Contains("现在进行时"), "Sanitizer should replace hallucinated tense explanation.");

        var validContextExplanation = new GrammarCorrection(2, 2, "go", "went", "时态", "yesterday 表示过去时间，动词 go 需用过去式 went。");
        GrammarCorrection preservedCtx = LocalEnglishTutorService.SanitizeSmallModelCorrection(
            validContextExplanation, "I go to school yesterday.");
        Equal("yesterday 表示过去时间，动词 go 需用过去式 went。", preservedCtx.Explanation,
            "Sanitizer must preserve valid explanations citing context words from the source sentence.");

        // 6b. Misspelled negation fixes must not be dropped as polarity flips, while true polarity flips stay blocked
        True(GrammarCorrectionValidator.LocateAndNormalize("I canot swim.", -1, 0, "canot", "cannot", "拼写", "拼写错误") != null,
            "Validator should accept spelling fix canot -> cannot.");
        True(GrammarCorrectionValidator.LocateAndNormalize("They didnot come.", -1, 0, "didnot", "did not", "拼写", "拼写错误") != null,
            "Validator should accept spacing fix didnot -> did not.");
        True(GrammarCorrectionValidator.LocateAndNormalize("He doesnot know.", -1, 0, "doesnot", "does not", "拼写", "拼写错误") != null,
            "Validator should accept spacing fix doesnot -> does not.");
        True(GrammarCorrectionValidator.LocateAndNormalize("She dosent like tea.", -1, 0, "dosent", "doesn't", "拼写", "拼写错误") != null,
            "Validator should accept spelling fix dosent -> doesn't.");
        True(GrammarCorrectionValidator.LocateAndNormalize("She doens't like tea.", -1, 0, "doens't", "doesn't", "拼写", "拼写错误") != null,
            "Validator should accept spelling fix doens't -> doesn't.");
        True(GrammarCorrectionValidator.LocateAndNormalize("I can swim.", -1, 0, "can", "cannot", "语法", "否定") == null,
            "Validator must still reject true polarity flip can -> cannot.");
        True(GrammarCorrectionValidator.LocateAndNormalize("I can swim.", -1, 0, "can", "can't", "语法", "否定") == null,
            "Validator must still reject true polarity flip can -> can't.");

        // 7. Qwen3 <think>...</think> stripping (both static and streaming across split chunks)
        Equal("Great job! What color do you like?",
            LocalEnglishTutorService.StripThinkBlocks("<think>\n\n</think>\n\nGreat job! What color do you like?"),
            "StripThinkBlocks should remove empty Qwen3 think tags cleanly.");
        Equal("{\"corrections\":[]}",
            LocalEnglishTutorService.StripThinkBlocks("<think>Let me check grammar carefully.</think>\n{\"corrections\":[]}"),
            "StripThinkBlocks should remove non-empty Qwen3 think blocks before JSON.");

        var collectMethod = typeof(LocalEnglishTutorService).GetMethod(
            "CollectGenerationAsync",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        async IAsyncEnumerable<string> FakeQwen3Stream()
        {
            yield return "<th";
            await Task.Yield();
            yield return "ink>\nLet me think";
            yield return " about this.\n</thi";
            yield return "nk>\n\nHello ";
            yield return "class!";
        }
        var streamedChunks = new List<string>();
        var progress = new Progress<string>(c => streamedChunks.Add(c));
        var sb = new StringBuilder();
        string collectedQwen3 = ((Task<string>)collectMethod.Invoke(null, new object[] { FakeQwen3Stream(), sb, progress, CancellationToken.None }))
            .GetAwaiter().GetResult();
        Equal("Hello class!", collectedQwen3, "Streaming CollectGenerationAsync should strip split <think> tags cleanly.");
        True(!string.Concat(streamedChunks).Contains("think"), "Streamed TTS chunks must never leak <think> reasoning.");

        // 8. Gemma 4 thought channel and trailing control-token stripping
        Equal("Hello! How are you?",
            LocalEnglishTutorService.StripThinkBlocks("<|channel>thought\nchecking\n<channel|>Hello! How are you?\n<|im_end|>"),
            "StripThinkBlocks should remove Gemma 4 thought channels and trailing control tokens.");
        async IAsyncEnumerable<string> FakeGemma4Stream()
        {
            yield return "Hello! ";
            await Task.Yield();
            yield return "How are you?\n<|im";
            yield return "_end|>";
        }
        var gemmaChunks = new List<string>();
        var gemmaSb = new StringBuilder();
        string collectedGemma = ((Task<string>)collectMethod.Invoke(null,
            new object[] { FakeGemma4Stream(), gemmaSb, new Progress<string>(c => gemmaChunks.Add(c)), CancellationToken.None }))
            .GetAwaiter().GetResult();
        Equal("Hello! How are you?", collectedGemma, "Streaming CollectGenerationAsync should strip split trailing control tokens.");
        True(!string.Concat(gemmaChunks).Contains("im_end"), "Streamed chunks must never leak <|im_end|>.");

        // 9. LaTeX inline-math cleaner + currency safety + ASCII/CJK boundary spacing
        Equal("根据牛顿第二定律 F = ma，当 m = 2.5 kg 且 a = 4 m/s^2 时，力是 10 N。",
            TranslationTextCleaner.CleanModelOutput(
                "According to Newton's second law F = ma, when m = 2.5 kg and a = 4 m/s^2, the force is 10 N.",
                "根据牛顿第二定律 $F = ma$，当 $m = 2.5 \\text{ kg}$ 且 $a = 4 \\text{ m/s}^2$ 时，力是 $10 \\text{ N}$。",
                TranslationDirection.EnglishToChinese),
            "CleanModelOutput should strip unexpected LaTeX math delimiters from plain-text physics translations.");
        Equal("It costs $5 and $10 today.",
            TranslationTextCleaner.StripUnexpectedLatexFormatting("今天花费5美元和10美元。", "It costs $5 and $10 today."),
            "StripUnexpectedLatexFormatting must never corrupt currency values.");
        Equal("DNA 图谱",
            TranslationTextCleaner.InsertSpacesBetweenAsciiAndCjk("DNA图谱"),
            "InsertSpacesBetweenAsciiAndCjk should separate glued ASCII acronyms from CJK characters.");
        True(TranslationTextCleaner.ContainsCjkCharacters("download the DNA图谱."),
            "ContainsCjkCharacters should detect leaked CJK characters inside English output.");
    }

    private static async Task RunAudioQualityTests()
    {
        AudioClip ambient = CreatePcm16Clip(16000, 2, sampleIndex =>
            (short)(Math.Sin(sampleIndex * 2.0 * Math.PI * 190 / 16000) * 320));
        AudioClip spokenPhrase = CreatePcm16Clip(16000, 4, sampleIndex =>
        {
            int sampleRate = 16000;
            return sampleIndex < sampleRate * 2
                ? (short)(Math.Sin(sampleIndex * 2.0 * Math.PI * 190 / sampleRate) * 160)
                : (short)(Math.Sin(sampleIndex * 2.0 * Math.PI * 220 / sampleRate) * 6000);
        });
        AudioQualityProfile profile = AudioQualityCalibration.CreateProfile(
            "winmm:test-device", "Test microphone", "Near field", ambient, spokenPhrase,
            new DateTimeOffset(2026, 12, 15, 8, 0, 0, TimeSpan.Zero));
        True(profile.IsCalibrated, "Completed microphone calibration profile");
        AudioQualityReport calibrated = AudioQualityAnalyzer.Analyze(spokenPhrase, profile);
        Equal(AudioQualityStatus.Usable, calibrated.Status, "Audio meeting calibrated quality thresholds");
        AudioQualityReport uncalibrated = AudioQualityAnalyzer.Analyze(spokenPhrase, null);
        Equal(AudioQualityStatus.Uncalibrated, uncalibrated.Status, "Audio without a matching profile");

        var request = new PronunciationAssessmentRequest("The quick brown fox.", spokenPhrase,
            calibrated, Guid.NewGuid(), Guid.NewGuid());
        using (var assessmentService = new UnavailablePronunciationAssessmentService())
        {
            PronunciationAssessmentResult assessment = await assessmentService.AssessAsync(
                request, CancellationToken.None);
            Equal(PronunciationAssessmentStatus.EngineUnavailable, assessment.Status,
                "Usable audio without an authorized pronunciation scoring engine");
            Equal(0, assessment.Feedback.Count, "No fabricated pronunciation score");
        }

        string temporaryDirectory = CreateTemporaryDirectory();
        try
        {
            string profileFile = Path.Combine(temporaryDirectory, "audio-profiles.json");
            var store = new FileAudioQualityProfileStore(profileFile);
            store.SaveProfile(profile);
            IReadOnlyList<AudioQualityProfile> savedProfiles = store.LoadProfiles();
            Equal(1, savedProfiles.Count, "Saved microphone profile count");
            Equal(profile.DeviceId, savedProfiles[0].DeviceId, "Saved microphone identity");
            Equal(profile.Placement, savedProfiles[0].Placement, "Saved microphone placement");

            string traversalDirectory = Path.Combine(temporaryDirectory, "traversal");
            Directory.CreateDirectory(traversalDirectory);
            File.WriteAllText(Path.Combine(traversalDirectory, "manifest.json"),
                "{\"schemaVersion\":1,\"files\":[{\"path\":\"../outside.bin\",\"size\":0,\"sha256\":\"" +
                new string('0', 64) + "\"}]}");
            bool rejectedTraversal = false;
            try { ModelFileManifestValidator.ValidateDirectory(traversalDirectory); }
            catch (ModelResourceException) { rejectedTraversal = true; }
            True(rejectedTraversal, "Model package manifest cannot read outside its directory");

            // Process-wide manifest SHA-256 cache hits cleanly and invalidates immediately if file is modified
            string cachedDir = Path.Combine(temporaryDirectory, "cached-manifest");
            Directory.CreateDirectory(cachedDir);
            string payloadPath = Path.Combine(cachedDir, "model.bin");
            byte[] payloadBytes = Encoding.UTF8.GetBytes("hello-model-weights-v1");
            File.WriteAllBytes(payloadPath, payloadBytes);
            string payloadHash;
            using (var sha = System.Security.Cryptography.SHA256.Create())
                payloadHash = BitConverter.ToString(sha.ComputeHash(payloadBytes)).Replace("-", string.Empty).ToLowerInvariant();
            File.WriteAllText(Path.Combine(cachedDir, "manifest.json"),
                "{\"schemaVersion\":1,\"files\":[{\"path\":\"model.bin\",\"size\":" + payloadBytes.Length +
                ",\"sha256\":\"" + payloadHash + "\"}]}");
            ModelFileManifestValidator.ClearCache();
            ModelFileManifestValidator.ValidateDirectory(cachedDir);
            ModelFileManifestValidator.ValidateDirectory(cachedDir); // Cache hit
            File.WriteAllBytes(payloadPath, Encoding.UTF8.GetBytes("tampered-weights-v2!!"));
            File.SetLastWriteTimeUtc(payloadPath, DateTime.UtcNow.AddSeconds(5));
            bool caughtTamper = false;
            try { ModelFileManifestValidator.ValidateDirectory(cachedDir); }
            catch (ModelResourceException) { caughtTamper = true; }
            True(caughtTamper, "Manifest validation cache must invalidate immediately when a model file changes.");
        }
        finally
        {
            Directory.Delete(temporaryDirectory, recursive: true);
        }
    }

    private static AudioClip CreatePcm16Clip(int sampleRate, int durationSeconds, Func<int, short> getSample)
    {
        int sampleCount = sampleRate * durationSeconds;
        byte[] pcm = new byte[sampleCount * 2];
        for (int sampleIndex = 0; sampleIndex < sampleCount; sampleIndex++)
        {
            short sample = getSample(sampleIndex);
            pcm[sampleIndex * 2] = (byte)(sample & 0xff);
            pcm[sampleIndex * 2 + 1] = (byte)((sample >> 8) & 0xff);
        }

        using var wave = new MemoryStream(44 + pcm.Length);
        using (var writer = new BinaryWriter(wave, Encoding.ASCII, leaveOpen: true))
        {
            writer.Write(Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(36 + pcm.Length);
            writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(sampleRate);
            writer.Write(sampleRate * 2);
            writer.Write((short)2);
            writer.Write((short)16);
            writer.Write(Encoding.ASCII.GetBytes("data"));
            writer.Write(pcm.Length);
            writer.Write(pcm);
        }

        return new AudioClip(wave.ToArray(), sampleRate, 1, 16, TimeSpan.FromSeconds(durationSeconds));
    }

    private static async Task RunSpeechSynthesisFallbackTest()
    {
        var primary = new StubSpeechSynthesisService(new InvalidOperationException("Primary model unavailable."));
        var fallback = new StubSpeechSynthesisService(null);
        var service = new FallbackSpeechSynthesisService(primary, fallback);
        SpeechSynthesisResult result = await service.SynthesizeAsync("Hello, class.", CancellationToken.None);
        Equal("Hello, class.", result.Text, "Local speech fallback text");
        Equal(1, primary.CallCount, "Primary local speech calls");
        Equal(1, fallback.CallCount, "Fallback local speech calls");
        await service.DisposeAsync();
        True(primary.IsDisposed && fallback.IsDisposed, "Both local speech services are disposed");

        var cancelledPrimary = new StubSpeechSynthesisService(new OperationCanceledException());
        var unusedFallback = new StubSpeechSynthesisService(null);
        var cancelledService = new FallbackSpeechSynthesisService(cancelledPrimary, unusedFallback);
        bool cancellationPropagated = false;
        try
        {
            await cancelledService.SynthesizeAsync("Hello.", CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
            cancellationPropagated = true;
        }
        True(cancellationPropagated, "Speech cancellation propagates");
        Equal(0, unusedFallback.CallCount, "Speech cancellation does not start fallback");
        await cancelledService.DisposeAsync();
    }

    private static async Task RunSystemSpeechDisposalTest()
    {
        var timeout = TimeSpan.FromSeconds(15);
        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var resume = new ManualResetEventSlim();
        using var service = new SystemSpeechSynthesisService(new SystemSpeechSynthesisOptions(speedProvider: () =>
        {
            // Pause inside the synthesis queue without depending on the speed of the installed voice.
            started.TrySetResult(true);
            resume.Wait(timeout);
            return 1.0f;
        }));
        if (service.GetAvailableEnglishVoices().Count == 0)
        {
            Console.WriteLine("SAPI_DISPOSAL status=SKIP reason=no_english_voice");
            return;
        }

        Task<SpeechSynthesisResult> active = service.SynthesizeAsync("Hello.", CancellationToken.None);
        Task queued;
        Task cleanup;
        try
        {
            await started.Task.WaitAsync(timeout);
            queued = service.SynthesizeAsync("Queued.", CancellationToken.None);
            cleanup = service.DisposeAsync();
            True(!cleanup.IsCompleted, "Disposal must wait for the active SAPI operation");
            True(ReferenceEquals(cleanup, service.DisposeAsync()), "Repeated disposal shares the pending task");
            Task rejected = service.SynthesizeAsync("New.", CancellationToken.None);
            True(rejected.IsFaulted && rejected.Exception.InnerException is ObjectDisposedException,
                "New synthesis must be rejected without waiting for the active operation");
        }
        finally
        {
            resume.Set();
        }

        Equal("Hello.", (await active.WaitAsync(timeout)).Text, "Active synthesis finishes normally");
        await cleanup.WaitAsync(timeout);
        try
        {
            await queued.WaitAsync(timeout);
            throw new InvalidOperationException("Queued synthesis started after disposal was requested.");
        }
        catch (ObjectDisposedException) { }
        Console.WriteLine("SAPI_DISPOSAL status=PASS");
    }

    private static async Task RunSystemSpeechCancellationRaceTest()
    {
        var checkVoices = new SystemSpeechSynthesisService();
        try
        {
            if (checkVoices.GetAvailableEnglishVoices().Count == 0)
            {
                Console.WriteLine("SAPI_CANCEL_RACE status=SKIP reason=no_english_voice");
                return;
            }
        }
        finally
        {
            await checkVoices.DisposeAsync();
        }

        var timeout = TimeSpan.FromSeconds(10);
        for (int attempt = 0; attempt < 8; attempt++)
        {
            using var cts = new CancellationTokenSource();
            using var service = new SystemSpeechSynthesisService(new SystemSpeechSynthesisOptions(speedProvider: () =>
            {
                // Cancel inside SynthesizeCoreAsync right before SpeakAsync is queued.
                cts.Cancel();
                return 1.0f;
            }));
            bool canceled = false;
            try
            {
                await service.SynthesizeAsync("The quick brown fox jumps over the lazy dog.", cts.Token).WaitAsync(timeout);
            }
            catch (OperationCanceledException)
            {
                canceled = true;
            }
            True(canceled, "SAPI synthesis canceled right before SpeakAsync must throw OperationCanceledException");
            await service.DisposeAsync().WaitAsync(timeout);
        }

        Console.WriteLine("SAPI_CANCEL_RACE status=PASS");
    }

    private static void RunCoreTests()
    {
        Equal(TranslationDirection.ChineseToEnglish,
            LanguageDirectionDetector.Detect("請兩人一組，轮流提问。"), "Chinese direction");
        Equal(TranslationDirection.EnglishToChinese,
            LanguageDirectionDetector.Detect("Please turn to page twelve."), "English direction");
        Equal(TranslationDirection.ChineseToEnglish,
            LanguageDirectionDetector.Detect("这是一个AI classroom example"), "Mixed Chinese-frame input with English nouns");
        Equal(TranslationDirection.ChineseToEnglish,
            LanguageDirectionDetector.Detect("这是AI课堂"), "Majority-Chinese mixed input");
        Equal(TranslationDirection.EnglishToChinese,
            LanguageDirectionDetector.Detect("Hello everyone, today we study 语法 and 词汇."), "Majority-English mixed input");
        Equal(TranslationDirection.Unknown,
            LanguageDirectionDetector.Detect("مرحبا"), "Unsupported script");
        True(LanguageDirectionDetector.IsNumericOrPunctuationOnly(" １２，345! 😀 "), "Numeric and punctuation input");
        True(!LanguageDirectionDetector.IsNumericOrPunctuationOnly("page 12"), "Text with digits");

        const string catalogJson = "{\"schemaVersion\":1,\"phrases\":[" +
            "{\"direction\":\"en-zh\",\"source\":\"Please turn to page twelve.\",\"translation\":\"请翻到第十二页。\",\"approval\":\"approved\"}," +
            "{\"direction\":\"zh-en\",\"source\":\"先别打开课本。\",\"translation\":\"Do not open your books yet.\",\"approval\":\"candidate\"}]}";
        using var phraseStream = new MemoryStream(Encoding.UTF8.GetBytes(catalogJson));
        ClassroomPhraseCatalog catalog = ClassroomPhraseCatalog.Load(phraseStream);
        True(catalog.TryTranslate("  PLEASE   TURN TO PAGE TWELVE? ",
            TranslationDirection.EnglishToChinese, out string knownPhrase), "Approved phrase match");
        Equal("请翻到第十二页。", knownPhrase, "Approved phrase output");
        True(!catalog.TryTranslate("先别打开课本。", TranslationDirection.ChineseToEnglish, out _),
            "Unapproved phrase must not be used");

        Guid sessionId = Guid.NewGuid();
        Guid turnId = Guid.NewGuid();
        var request = new TranslationRequest("AI你好", TranslationDirection.Auto, sessionId, turnId, revision: 12);
        var result = new TranslationResult(request, request.Text, TranslationDirection.Unknown,
            TranslationStatus.DirectionRequired, TimeSpan.Zero);
        Equal(sessionId, result.SessionId, "Session correlation");
        Equal(turnId, result.TurnId, "Turn correlation");
        Equal(12L, result.Revision, "Revision correlation");

        // LanguageRoutingSpeechSynthesisService WAV chunk size overflow safety (chunkSize = int.MaxValue)
        byte[] overflowWav = new byte[64];
        Encoding.ASCII.GetBytes("RIFF").CopyTo(overflowWav, 0);
        BitConverter.GetBytes(overflowWav.Length - 8).CopyTo(overflowWav, 4);
        Encoding.ASCII.GetBytes("WAVE").CopyTo(overflowWav, 8);
        Encoding.ASCII.GetBytes("JUNK").CopyTo(overflowWav, 12);
        BitConverter.GetBytes(int.MaxValue).CopyTo(overflowWav, 16);
        var overflowClip = new AudioClip(overflowWav, 16000, 1, 16, TimeSpan.FromMilliseconds(50));
        AudioClip validClip = CreatePcm16Clip(16000, 1, i => (short)(Math.Sin(i * 0.1) * 3000));
        using (var enStub = new FixedClipSpeechSynthesisService(overflowClip))
        using (var zhStub = new FixedClipSpeechSynthesisService(validClip))
        using (var router = new LanguageRoutingSpeechSynthesisService(enStub, zhStub))
        {
            SpeechSynthesisResult routed = router.SynthesizeAsync("Hello 你好", CancellationToken.None).GetAwaiter().GetResult();
            True(routed != null && routed.Audio != null && routed.Audio.CopyWaveData().Length >= 44,
                "WAV chunk int.MaxValue overflow must break safely instead of looping or throwing");
        }

        // ModelFileManifestValidator invalid path characters and trailing-slash cache key normalization
        string manifestDir = CreateTemporaryDirectory();
        try
        {
            ModelFileManifestValidator.ClearCache();
            string dataFile = Path.Combine(manifestDir, "model.bin");
            byte[] payload = Encoding.UTF8.GetBytes("hello-model");
            File.WriteAllBytes(dataFile, payload);
            string sha256;
            using (var sha = System.Security.Cryptography.SHA256.Create())
                sha256 = BitConverter.ToString(sha.ComputeHash(payload)).Replace("-", string.Empty).ToLowerInvariant();

            string validManifest = "{\"schemaVersion\":1,\"files\":[{\"path\":\"model.bin\",\"size\":" + payload.Length + ",\"sha256\":\"" + sha256 + "\"}]}";
            string manifestPath = Path.Combine(manifestDir, "manifest.json");
            File.WriteAllText(manifestPath, validManifest, Encoding.UTF8);

            string dirWithSlash = manifestDir.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            ModelFileManifestValidator.ValidateDirectory(manifestDir);
            ModelFileManifestValidator.ValidateDirectory(dirWithSlash);

            // Rewrite manifest with invalid path characters (e.g. NUL / colon / pipe) and advance timestamp.
            string invalidPathManifest = "{\"schemaVersion\":1,\"files\":[{\"path\":\"bad\\u0000:name|?.bin\",\"size\":1,\"sha256\":\"" + sha256 + "\"}]}";
            File.WriteAllText(manifestPath, invalidPathManifest, Encoding.UTF8);
            File.SetLastWriteTimeUtc(manifestPath, DateTime.UtcNow.AddSeconds(5));

            bool slashFailed = false;
            try { ModelFileManifestValidator.ValidateDirectory(dirWithSlash); }
            catch (ModelResourceException) { slashFailed = true; }
            True(slashFailed, "Invalid path in manifest must throw ModelResourceException");

            bool bareFailed = false;
            try { ModelFileManifestValidator.ValidateDirectory(manifestDir); }
            catch (ModelResourceException) { bareFailed = true; }
            True(bareFailed, "Normalized cache key must evict trailing-slash and bare directory entries together");
        }
        finally
        {
            ModelFileManifestValidator.ClearCache();
            Directory.Delete(manifestDir, true);
        }
    }

    private sealed class FixedClipSpeechSynthesisService : ILocalSpeechSynthesisService
    {
        private readonly AudioClip _clip;
        public FixedClipSpeechSynthesisService(AudioClip clip) => _clip = clip;
        public Task<SpeechSynthesisResult> SynthesizeAsync(string text, CancellationToken cancellationToken) =>
            Task.FromResult(new SpeechSynthesisResult(_clip, text, TimeSpan.FromMilliseconds(5)));
        public void Dispose() { }
        public Task DisposeAsync() => Task.CompletedTask;
    }

    private static void RunPlanBUpgradeTests()
    {
        // 1. Unsorted grammar corrections must apply cleanly without corrupting text.
        const string sentence = "I go there yesterday and ate two apple.";
        var unsorted = new[]
        {
            new GrammarCorrection(29, 9, "two apple", "two apples", "number", "Plural noun after two."),
            new GrammarCorrection(0, 20, "I go there yesterday", "I went there yesterday", "tense", "Past tense with yesterday.")
        };
        string applied = GrammarCorrectionValidator.Apply(sentence, unsorted);
        Equal("I went there yesterday and ate two apples.", applied, "Unsorted grammar corrections applied in order");

        // 2. TranslationTextCleaner cleans Vosk Chinese spacing, PUA mojibake, and stray subtitle dashes.
        Equal("我喜欢吃苹果",
            TranslationTextCleaner.NormalizeSourceForDirection("我 喜欢 吃 苹果", TranslationDirection.ChineseToEnglish),
            "Collapse CJK inter-word spaces");
        Equal("我在学习 English grammar",
            TranslationTextCleaner.NormalizeSourceForDirection("我 在 学习 English grammar", TranslationDirection.ChineseToEnglish),
            "Preserve English spaces when collapsing CJK spaces");
        Equal("你好！",
            TranslationTextCleaner.CleanModelOutput("Hi!", "\"你好\uE4CF！\"", TranslationDirection.EnglishToChinese),
            "Clean PUA mojibake and wrapping quotes");
        Equal("Hello, teacher.",
            TranslationTextCleaner.CleanModelOutput("老师好", "- Hello, teacher.", TranslationDirection.ChineseToEnglish),
            "Clean stray OpenSubtitles leading dash");

        // 3. Unpaired surrogate must not crash ClassroomPhraseCatalog.
        True(!ClassroomPhraseCatalog.Empty.TryTranslate("Hello \uD800 world", TranslationDirection.EnglishToChinese, out _),
            "Unpaired surrogate safe in phrase catalog");

        // 4. OpenAI-compatible DeepSeek endpoint resolution.
        var ds1 = new OpenAiCompatibleTranslationOptions(true, "https://api.deepseek.com", "sk-test", "deepseek-v4.1");
        Equal("https://api.deepseek.com/v1/chat/completions", ds1.ResolveChatCompletionsUri().AbsoluteUri,
            "Resolve DeepSeek root base URL");
        var ds2 = new OpenAiCompatibleTranslationOptions(true, "https://api.deepseek.com/v1/", "sk-test", "deepseek-chat");
        Equal("https://api.deepseek.com/v1/chat/completions", ds2.ResolveChatCompletionsUri().AbsoluteUri,
            "Resolve DeepSeek /v1 base URL");
        var ds3 = new OpenAiCompatibleTranslationOptions(true, "https://proxy.example.com/v1/chat/completions", "sk-test", "deepseek-v4.1");
        Equal("https://proxy.example.com/v1/chat/completions", ds3.ResolveChatCompletionsUri().AbsoluteUri,
            "Resolve full chat completions URL");
    }

    private static async Task RunHybridFallbackTests()
    {
        // Translation fallback chain: Online fails -> Local Qwen succeeds -> Marian untouched.
        var failingOnline = new StubTranslationService(error: new TranslationEngineException("Network down"));
        var workingQwen = new StubTranslationService(translation: "你好，世界！", providerName: "本地 Qwen");
        var unusedMarian = new StubTranslationService(translation: "哈啰世界", providerName: "离线 Marian");

        var hybrid = new FallbackTranslationService(new[]
        {
            new TranslationProviderStage("在线 API", failingOnline, isEnabled: () => true),
            new TranslationProviderStage("本地 Qwen", workingQwen, isEnabled: () => true),
            new TranslationProviderStage("离线 Marian", unusedMarian, isEnabled: () => true)
        });

        TranslationResult result = await hybrid.TranslateAsync(
            new TranslationRequest("Hello, world!", TranslationDirection.Auto), CancellationToken.None);
        Equal("你好，世界！", result.TranslatedText, "Hybrid translation fallback output");
        Equal(1, failingOnline.CallCount, "Online provider attempted first");
        Equal(1, workingQwen.CallCount, "Local Qwen provider used on fallback");
        Equal(0, unusedMarian.CallCount, "Marian not invoked after Qwen succeeds");
        True(result.ProviderName.Contains("已回退"), "Fallback provider name annotated");
        await hybrid.DisposeAsync();

        // Speech recognition fallback: SenseVoice skipped when unavailable -> Vosk runs.
        var unusedSenseVoice = new StubSpeechRecognitionService(text: "sensevoice");
        var workingVosk = new StubSpeechRecognitionService(text: "vosk fallback");
        var asrFallback = new FallbackSpeechRecognitionService(
            unusedSenseVoice, workingVosk, canUsePrimary: () => false);
        AudioClip sample = CreatePcm16Clip(16000, 1, i => (short)(Math.Sin(i * 0.1) * 2000));
        SpeechRecognitionResult asrResult = await asrFallback.TranscribeAsync(
            new SpeechRecognitionRequest(sample, SpeechLanguage.English), CancellationToken.None);
        Equal("vosk fallback", asrResult.Text, "ASR fallback used when SenseVoice unavailable");
        Equal(0, unusedSenseVoice.CallCount, "Unavailable primary ASR not called");
        Equal(1, workingVosk.CallCount, "Fallback ASR invoked");
        await asrFallback.DisposeAsync();
    }

    private static async Task RunCancellationTest()
    {
        string temporaryDirectory = CreateTemporaryDirectory();
        var service = new MarianTranslationService(new MarianTranslationOptions(temporaryDirectory));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        bool cancelled = false;
        try
        {
            await service.TranslateAsync(new TranslationRequest("Hello", TranslationDirection.Auto), cancellation.Token);
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
        }
        finally
        {
            await service.DisposeAsync();
            Directory.Delete(temporaryDirectory, true);
        }

        True(cancelled, "Cancelled translation request");
    }

    private static async Task RunMissingModelTest()
    {
        string temporaryDirectory = CreateTemporaryDirectory();
        var service = new MarianTranslationService(new MarianTranslationOptions(temporaryDirectory));
        bool unavailable = false;
        try
        {
            await service.TranslateAsync(new TranslationRequest("请翻译这句话", TranslationDirection.ChineseToEnglish),
                CancellationToken.None);
        }
        catch (TranslationResourceException)
        {
            unavailable = true;
        }
        finally
        {
            await service.DisposeAsync();
            Directory.Delete(temporaryDirectory, true);
        }

        True(unavailable, "Missing translation model status");
    }

    private static void RunTutorModelSelectionTests()
    {
        string directory = CreateTemporaryDirectory();
        string AddCandidate(string name)
        {
            string path = Path.Combine(directory, name);
            using var file = File.Create(path);
            file.SetLength(100L * 1024 * 1024 + 1);
            return path;
        }

        try
        {
            AddCandidate("qwen2.5-1.5b-instruct-q4_k_m.gguf");
            AddCandidate("mmproj-gemma-4-E4B-it.gguf");
            AddCandidate("gemma-4-E4B-it-mmproj.gguf");
            True(LocalEnglishTutorService.FindModelFile(directory) == null,
                "Retired models and vision projectors must not enable the local tutor.");
            string gemma = AddCandidate(TutorModelLocator.DefaultModelFile);
            Equal(gemma, LocalEnglishTutorService.FindModelFile(directory), "Select the Gemma text model.");
            Equal(gemma, TutorModelLocator.FindModelFile(directory), "The UI and the worker must agree on the model.");
        }
        finally { Directory.Delete(directory, true); }
    }

    private static async Task RunLlmBindingAndMissingModelTest()
    {
        // Guard runtime assembly binding for ClassroomAi.Llm -> Microsoft.Bcl.AsyncInterfaces (IAsyncEnumerable<string>)
        // and System.Text.Json 10.0.16 even when no external GGUF model is provided.
        var collectMethod = typeof(LocalEnglishTutorService).GetMethod(
            "CollectGenerationAsync",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        True(collectMethod != null, "LocalEnglishTutorService.CollectGenerationAsync reflection lookup");

        static async IAsyncEnumerable<string> FakeStream()
        {
            yield return "Hello ";
            await Task.Yield();
            yield return "class!";
        }

        var output = new StringBuilder();
        var task = (Task<string>)collectMethod.Invoke(null, new object[] { FakeStream(), output, null, CancellationToken.None });
        string collected = await task;
        Equal("Hello class!", collected, "LocalEnglishTutorService IAsyncEnumerable binding check");

        string jsonVersion = System.Diagnostics.FileVersionInfo
            .GetVersionInfo(typeof(System.Text.Json.JsonDocument).Assembly.Location).ProductVersion ?? string.Empty;
        True(jsonVersion.StartsWith("10.0.16", StringComparison.Ordinal),
            "Runtime System.Text.Json should load patched 10.0.16, actual: " + jsonVersion);

        string temporaryDirectory = CreateTemporaryDirectory();
        var tutor = new LocalEnglishTutorService(new LocalTutorOptions(temporaryDirectory));
        bool missingDetected = false;
        try
        {
            await tutor.ReplyAsync(
                new TutorRequest("Hello", "Greetings", Array.Empty<ConversationMessage>()),
                CancellationToken.None);
        }
        catch (Exception ex) when (ex is ModelResourceException || ex is FileNotFoundException || ex is InvalidOperationException)
        {
            missingDetected = true;
        }
        finally
        {
            await tutor.DisposeAsync();
            Directory.Delete(temporaryDirectory, true);
        }

        True(missingDetected, "Missing local LLM model should fail gracefully");
    }

    private static async Task RunModelSmokeTest(string modelDirectory)
    {
        var service = new MarianTranslationService(new MarianTranslationOptions(modelDirectory));
        try
        {
            await TranslateAndPrint(service, TranslationDirection.EnglishToChinese,
                "Please turn to page twelve.");
            await TranslateAndPrint(service, TranslationDirection.ChineseToEnglish,
                "我最喜欢的科目是英语。");
            await TranslateAndPrint(service, TranslationDirection.EnglishToChinese,
                "There are thirteen students in the classroom, not thirty.");
            await TranslateAndPrint(service, TranslationDirection.ChineseToEnglish,
                "请两人一组，轮流提问。");
        }
        finally
        {
            await service.DisposeAsync();
        }
    }

    private static async Task RunFullModelSmokeTest(string modelRoot, string waveFilePath)
    {
        AudioClip audio = ReadWaveFile(waveFilePath);
        const string referenceText = "Ask not what your country can do for you, ask what you can do for your country.";

        var recognizer = new VoskSpeechRecognitionService(new VoskSpeechRecognitionOptions(
            Path.Combine(modelRoot, "ASR", "zh"),
            Path.Combine(modelRoot, "ASR", "en"),
            numberOfThreads: 1));
        try
        {
            SpeechRecognitionResult recognition = await recognizer.TranscribeAsync(
                new SpeechRecognitionRequest(audio, SpeechLanguage.English), CancellationToken.None);
            if (string.IsNullOrWhiteSpace(recognition.Text))
                throw new InvalidOperationException("The English Vosk smoke recording returned an empty transcript.");
            Console.WriteLine("English ASR smoke: " + recognition.Text);
        }
        finally
        {
            await recognizer.DisposeAsync();
        }

        var aligner = new SherpaForcedAlignmentService(new ForcedAlignmentOptions(
            Path.Combine(modelRoot, "Alignment"), expectedSampleRate: audio.SampleRate));
        try
        {
            ForcedAlignmentResult alignment = await aligner.AlignAsync(
                new ForcedAlignmentRequest(referenceText, audio), CancellationToken.None);
            if (alignment.Status != ForcedAlignmentStatus.Completed || alignment.Words.Count == 0)
                throw new InvalidOperationException("The MFA smoke recording was not aligned: " + alignment.Message);
            Console.WriteLine($"Forced alignment smoke: {alignment.Words.Count} words with timing only. No pronunciation score was produced.");
        }
        finally
        {
            await aligner.DisposeAsync();
        }

        var tutor = new LocalEnglishTutorService(new LocalTutorOptions(
            Path.Combine(modelRoot, "Tutor"), numberOfThreads: 2, contextSize: 2048,
            maximumResponseTokens: 64, maximumHistoryMessages: 2, maximumMessageCharacters: 240));
        try
        {
            var conversationRequest = new TutorRequest("Hello. Please ask me one short question about animals.",
                "English conversation", Array.Empty<ConversationMessage>());
            TutorReply reply = await tutor.ReplyAsync(conversationRequest, CancellationToken.None);
            if (string.IsNullOrWhiteSpace(reply.Text))
                throw new InvalidOperationException("The local tutor smoke test returned an empty reply.");
            Console.WriteLine("Local tutor smoke: " + reply.Text.Replace(Environment.NewLine, " "));

            var grammarRequest = new GrammarFeedbackRequest("I have two apple.", "", conversationRequest.SessionId,
                Guid.NewGuid());
            GrammarFeedbackResult grammar = await tutor.ReviewAsync(grammarRequest, CancellationToken.None);
            if (!string.Equals(grammar.OriginalText, grammarRequest.OriginalText, StringComparison.Ordinal))
                throw new InvalidOperationException("The grammar smoke test did not preserve the original text.");
            Console.WriteLine($"Grammar feedback smoke: {grammar.Corrections.Count} correction suggestions returned for the unchanged source sentence.");
        }
        finally
        {
            await tutor.DisposeAsync();
        }
    }

    private static AudioClip ReadWaveFile(string waveFilePath)
    {
        byte[] wave = File.ReadAllBytes(waveFilePath);
        if (wave.Length < 12 || Encoding.ASCII.GetString(wave, 0, 4) != "RIFF" ||
            Encoding.ASCII.GetString(wave, 8, 4) != "WAVE")
            throw new InvalidDataException("The AI classroom smoke recording is not a RIFF/WAVE file.");

        short encoding = 0;
        short channels = 0;
        short bitsPerSample = 0;
        int sampleRate = 0;
        byte[] samples = null;
        int offset = 12;
        while (offset + 8 <= wave.Length)
        {
            string chunkId = Encoding.ASCII.GetString(wave, offset, 4);
            int chunkLength = BitConverter.ToInt32(wave, offset + 4);
            if (chunkLength < 0 || offset + 8L + chunkLength > wave.Length)
                throw new InvalidDataException("The AI classroom smoke recording has an invalid WAV chunk length.");

            int chunkOffset = offset + 8;
            if (chunkId == "fmt " && chunkLength >= 16)
            {
                encoding = BitConverter.ToInt16(wave, chunkOffset);
                channels = BitConverter.ToInt16(wave, chunkOffset + 2);
                sampleRate = BitConverter.ToInt32(wave, chunkOffset + 4);
                bitsPerSample = BitConverter.ToInt16(wave, chunkOffset + 14);
            }
            else if (chunkId == "data")
            {
                samples = new byte[chunkLength];
                Buffer.BlockCopy(wave, chunkOffset, samples, 0, chunkLength);
            }

            offset += 8 + chunkLength + (chunkLength & 1);
        }

        if (encoding != 1 || channels != 1 || bitsPerSample != 16 || sampleRate <= 0 || samples == null)
            throw new InvalidDataException("The smoke audio must be mono PCM16 with a valid sample rate.");
        TimeSpan duration = TimeSpan.FromSeconds((double)samples.Length / (sampleRate * 2));
        return new AudioClip(wave, sampleRate, channels, bitsPerSample, duration);
    }

    private static async Task TranslateAndPrint(
        ITranslationService service,
        TranslationDirection direction,
        string text)
    {
        TranslationResult result = await service.TranslateAsync(
            new TranslationRequest(text, direction), CancellationToken.None);
        if (result.Status != TranslationStatus.Translated && result.Status != TranslationStatus.PhraseMatched)
            throw new InvalidOperationException("The model smoke test did not return a translation for: " + text);
        Console.WriteLine($"{direction}: {text} -> {result.TranslatedText} ({result.Elapsed.TotalMilliseconds:F0} ms)");
    }

    private static string GetModelDirectory(string[] args)
    {
        int optionIndex = Array.FindIndex(args, value => value == "--model-smoke");
        if (optionIndex < 0) return null;
        if (optionIndex + 1 >= args.Length)
            throw new ArgumentException("--model-smoke requires the Models/Translation directory.");
        return Path.GetFullPath(args[optionIndex + 1]);
    }

    private static string[] GetFullModelSmokeArguments(string[] args)
    {
        int optionIndex = Array.FindIndex(args, value => value == "--ai-classroom-smoke");
        if (optionIndex < 0) return null;
        if (optionIndex + 2 >= args.Length)
            throw new ArgumentException("--ai-classroom-smoke requires a model root and a PCM16 WAV recording.");
        return new[] { Path.GetFullPath(args[optionIndex + 1]), Path.GetFullPath(args[optionIndex + 2]) };
    }

    private static string CreateTemporaryDirectory()
    {
        string path = Path.Combine(Path.GetTempPath(), "ClassroomAi.Tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static void Equal<T>(T expected, T actual, string name)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"{name} failed. Expected {expected}, received {actual}.");
    }

    private static void True(bool condition, string name)
    {
        if (!condition) throw new InvalidOperationException(name + " failed.");
    }

    private sealed class StubSpeechSynthesisService : ILocalSpeechSynthesisService
    {
        private readonly Exception _error;

        public int CallCount { get; private set; }
        public bool IsDisposed { get; private set; }

        public StubSpeechSynthesisService(Exception error)
        {
            _error = error;
        }

        public Task<SpeechSynthesisResult> SynthesizeAsync(string text, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CallCount++;
            if (_error != null) throw _error;
            var audio = new AudioClip(Array.Empty<byte>(), 16000, 1, 16, TimeSpan.Zero);
            return Task.FromResult(new SpeechSynthesisResult(audio, text, TimeSpan.Zero));
        }

        public void Dispose()
        {
            IsDisposed = true;
        }

        public Task DisposeAsync()
        {
            Dispose();
            return Task.CompletedTask;
        }
    }

    private static void RunKokoroPhonemizerTests()
    {
        True(!KokoroEnglishPhonemizer.IsBritishSpeaker(3), "af_heart is US speaker");
        True(!KokoroEnglishPhonemizer.IsBritishSpeaker(16), "am_michael is US speaker");
        True(KokoroEnglishPhonemizer.IsBritishSpeaker(21), "bf_emma is UK speaker");
        True(KokoroEnglishPhonemizer.IsBritishSpeaker(26), "bm_george is UK speaker");

        string dir = CreateTemporaryDirectory();
        try
        {
            string tokensPath = Path.Combine(dir, "tokens.txt");
            string usPath = Path.Combine(dir, "lexicon-us-en.txt");
            string gbPath = Path.Combine(dir, "lexicon-gb-en.txt");

            var tokenLines = new List<string>
            {
                ", 3", ". 4", "! 5", "? 6", "  16",
                "A 24", "I 25", "O 31", "Q 33", "W 39", "Y 41", "ᵊ 42",
                "a 43", "b 44", "d 46", "e 47", "f 48", "h 50", "i 51", "j 52", "k 53", "l 54",
                "m 55", "n 56", "o 57", "p 58", "s 61", "t 62", "u 63", "v 64", "w 65", "z 68",
                "ɑ 69", "ɐ 70", "ɒ 71", "æ 72", "ɔ 76", "ð 81", "ʤ 82", "ə 83", "ɛ 86", "ɜ 87",
                "ɡ 92", "ɪ 102", "ŋ 112", "θ 119", "ɹ 123", "ɾ 125", "ʃ 131", "ʧ 133", "ʊ 135", "ʌ 138",
                "ˈ 156", "ˌ 157", "ː 158", "ᵻ 177"
            };
            File.WriteAllLines(tokensPath, tokenLines, Encoding.UTF8);

            File.WriteAllLines(usPath, new[]
            {
                "water w ˈ ɔ ɾ ə ɹ",
                "student s t ˈ u d ᵊ n t",
                "sentence s ˈ ɛ n t ᵊ n s",
                "worry w ˈ ɜ ɹ i",
                "watch w ˈ ɑ ʧ",
                "need n ˈ i d",
                "emma ˈ ɛ m ə",
                "twenty t w ˈ ɛ n t i",
                "six s ˈ ɪ k s",
                "first f ˈ ɜ ɹ s t",
                "hello h ə l ˈ O",
                "and ˈ æ n d",
                "to t ˈ u",
                "of ˈ ʌ v",
                "for f ˈ ɔ ɹ",
                "no n ˈ O"
            }, Encoding.UTF8);

            File.WriteAllLines(gbPath, new[]
            {
                "water w ˈ ɔ ː t ə",
                "student s t j ˈ u ː d n t",
                "sentence s ˈ ɛ n t ᵊ n s",
                "worry w ˈ ʌ ɹ i"
            }, Encoding.UTF8);

            var phonemizer = new KokoroEnglishPhonemizer(tokensPath, usPath, gbPath);

            // Dialect selection
            Equal("wˈɔɾəɹ", phonemizer.PhonemizeText("water", isBritish: false), "US dialect pronunciation");
            Equal("wˈɔːtə", phonemizer.PhonemizeText("water", isBritish: true), "UK dialect pronunciation");
            Equal("wˈɔɾəɹ ənd wˈɔɾəɹ", phonemizer.PhonemizeText("water and water", false),
                "Sentence conjunction uses its weak form");
            Equal("ˈænd", phonemizer.PhonemizeText("and", false), "Isolated conjunction keeps its strong form");
            Equal("ˈænd wˈɔɾəɹ", phonemizer.PhonemizeText("AND water", false), "Explicit emphasis keeps its strong form");
            Equal("tə wˈɔɾəɹ", phonemizer.PhonemizeText("to water", false), "Weak to before consonant");
            Equal("tu ˈɛmə", phonemizer.PhonemizeText("to Emma", false), "To before vowel stays clear");
            Equal("fə wˈɔːtə", phonemizer.PhonemizeText("for water", true), "British weak for before consonant");
            Equal("fəɹ ˈɛmə", phonemizer.PhonemizeText("for Emma", true), "British linking r before vowel");
            Equal("əv wˈɔɾəɹ", phonemizer.PhonemizeText("of water", false), "Sentence preposition uses its weak form");

            // Morphological inflections (never skipped!)
            Equal("stˈudᵊnts", phonemizer.PhonemizeText("students", isBritish: false), "Regular voiceless plural -s");
            Equal("sˈɛntᵊnsᵻz", phonemizer.PhonemizeText("sentences", isBritish: false), "US sibilant plural -es");
            Equal("sˈɛntᵊnsɪz", phonemizer.PhonemizeText("sentences", isBritish: true), "UK sibilant plural -es");
            Equal("wˈɜɹiz", phonemizer.PhonemizeText("worries", isBritish: false), "Regular -ies plural");
            Equal("wˈɑʧt", phonemizer.PhonemizeText("watched", isBritish: false), "Voiceless past -ed");
            Equal("nˈidᵻd", phonemizer.PhonemizeText("needed", isBritish: false), "US /d/ past -ed");
            Equal("ˈɛməz", phonemizer.PhonemizeText("Emma's", isBritish: false), "Possessive 's");

            // Numbers & ordinals
            True(phonemizer.PhonemizeText("2026 1st", isBritish: false).Contains("fˈɜɹst"), "Year and ordinal expansion");

            // Unknown word fallback never drops word
            string unknown = phonemizer.PhonemizeText("Zylophix", isBritish: false);
            True(unknown.Length >= 4, "Rule-based fallback phonemizes unseen word");

            // Multi-sentence chunking
            int[][] chunks = phonemizer.PhonemizeToCodepoints("Hello students! No worries.", isBritish: false);
            Equal(2, chunks.Length, "Splits into two sentence phoneme chunks");
            Equal(1, phonemizer.PhonemizeToCodepoints("Mr. Smith is a student.", false).Length,
                "Honorific abbreviation does not reset sentence prosody");
            Equal(1, phonemizer.PhonemizeToCodepoints("The U.S. student needs water.", false).Length,
                "Dotted acronym does not split a sentence");

            // Chinese & mixed Chinese-English Kokoro phonemizer (including Mandarin tone sandhi)
            string zhPath = Path.Combine(dir, "lexicon-zh.txt");
            File.WriteAllLines(zhPath, new[]
            {
                "你好 n i ↓ x a u ↓",
                "早饭 ʦ a u ↓ f a ↘ n",
                "吃 ꭧ ʰ ɨ →",
                "了 l ə",
                "吗 m a",
                "不错 p u ↘ ʦ ʰ w o ↘",
                "一 i →",
                "样 j a ↘ ŋ",
                "只 ꭧ ɨ →",
                "第 t i ↘"
            }, Encoding.UTF8);
            var zhTokens = new List<string>(tokenLines) { "→ 171", "↗ 172", "↘ 173", "↓ 169", "ʦ 20", "ꭧ 23", "ʰ 162", "ɨ 101", "x 66" };
            File.WriteAllLines(tokensPath, zhTokens, Encoding.UTF8);
            var bilingualPhonemizer = new KokoroEnglishPhonemizer(tokensPath, usPath, gbPath, zhPath);
            True(bilingualPhonemizer.HasChineseLexicon, "Loads Chinese lexicon");
            True(KokoroEnglishPhonemizer.ContainsChineseCharacters("你好！"), "Detects Chinese characters");
            True(!KokoroEnglishPhonemizer.ContainsChineseCharacters("Hello!"), "Does not flag pure English as Chinese");
            string zhIpa = bilingualPhonemizer.PhonemizeText("你好！吃早饭了吗？", isBritish: false);
            True(zhIpa.Contains("ni↗xau↓"), "Applies 3rd-tone sandhi to 你好 (↓ ↓ -> ↗ ↓)");
            True(zhIpa.Contains("ʦau↓fa↘n"), "Matches multi-character word via FMM");
            Equal("pu↗ʦʰwo↘", bilingualPhonemizer.PhonemizeText("不错", isBritish: false), "Applies 不 tone sandhi before 4th tone");
            Equal("i↗ja↘ŋ", bilingualPhonemizer.PhonemizeText("一样", isBritish: false), "Applies 一 tone sandhi before 4th tone");
            Equal("i↘ꭧɨ→", bilingualPhonemizer.PhonemizeText("一只", isBritish: false), "Applies 一 tone sandhi before 1st tone");
            Equal("ti↘i→", bilingualPhonemizer.PhonemizeText("第一", isBritish: false), "Preserves ordinal 一 tone after 第");
            int[][] zhChunks = bilingualPhonemizer.PhonemizeToCodepoints("你好！吃早饭了吗？", isBritish: false);
            Equal(2, zhChunks.Length, "Splits Chinese punctuation into two chunks");

            // Kokoro v1.1-zh numeric tone sandhi (1 2 3 4 5)
            string zhV11Path = Path.Combine(dir, "lexicon-zh-v11.txt");
            File.WriteAllLines(zhV11Path, new[]
            {
                "很 ㄏ ㄣ 3",
                "好 ㄏ ㄠ 3",
                "一 ㄧ 1",
                "样 阳 4",
                "不 ㄅ ㄨ 4",
                "对 ㄉ ㄨ ㄟ 4"
            }, Encoding.UTF8);
            var zhV11Tokens = new List<string>(tokenLines)
            {
                "ㄏ 88", "ㄣ 121", "ㄠ 108", "ㄧ 127", "阳 149", "ㄅ 30", "ㄨ 134", "ㄉ 40", "ㄟ 107",
                "1 171", "2 172", "3 169", "4 173", "5 170"
            };
            string v11TokensPath = Path.Combine(dir, "tokens-v11.txt");
            File.WriteAllLines(v11TokensPath, zhV11Tokens, Encoding.UTF8);
            var v11Phonemizer = new KokoroEnglishPhonemizer(v11TokensPath, usPath, gbPath, zhV11Path);
            Equal("ㄏㄣ2ㄏㄠ3", v11Phonemizer.PhonemizeText("很好", isBritish: false), "Applies v1.1-zh 3+3 -> 2+3 tone sandhi");
            Equal("ㄧ2阳4", v11Phonemizer.PhonemizeText("一样", isBritish: false), "Applies v1.1-zh 一+4 -> 2+4 tone sandhi");
            Equal("ㄅㄨ2ㄉㄨㄟ4", v11Phonemizer.PhonemizeText("不对", isBritish: false), "Applies v1.1-zh 不+4 -> 2+4 tone sandhi");

            // SpeechSentenceSplitter streaming & abbreviation checks
            IReadOnlyList<string> split = SpeechSentenceSplitter.SplitIntoSentences(
                "Hi! I'm Mr. Smith from the U.S. It costs $3.50 today. Would you like to practice together?");
            Equal(3, split.Count, "Splits into 3 natural spoken sentences without breaking Mr., U.S., or $3.50");
            Equal("Hi! I'm Mr. Smith from the U.S.", split[0], "Keeps short greeting merged with first sentence and preserves abbreviations");
            Equal("It costs $3.50 today.", split[1], "Preserves decimal number inside sentence");
            Equal("Would you like to practice together?", split[2], "Emits final question");

            var inc = new SpeechSentenceSplitter.IncrementalSentenceBuffer();
            var emitted = new List<string>();
            foreach (string piece in new[] { "Great job, ", "Emma! ", "You spoke very ", "clearly today. ", "What shall we ", "try next?" })
                emitted.AddRange(inc.Append(piece));
            string tail = inc.Flush();
            if (!string.IsNullOrEmpty(tail)) emitted.Add(tail);
            Equal(2, emitted.Count, "Incremental streaming emits first sentence before stream ends");
            Equal("Great job, Emma! You spoke very clearly today.", emitted[0], "First streamed sentence");
            Equal("What shall we try next?", emitted[1], "Flushed second sentence");
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private sealed class StubTranslationService : ITranslationService
    {
        private readonly string _translation;
        private readonly string _providerName;
        private readonly Exception _error;

        public int CallCount { get; private set; }
        public bool IsDisposed { get; private set; }

        public StubTranslationService(string translation = null, string providerName = null, Exception error = null)
        {
            _translation = translation;
            _providerName = providerName;
            _error = error;
        }

        public Task<TranslationResult> TranslateAsync(TranslationRequest request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CallCount++;
            if (_error != null) throw _error;
            TranslationDirection dir = request.Direction == TranslationDirection.Auto
                ? LanguageDirectionDetector.Detect(request.Text)
                : request.Direction;
            return Task.FromResult(new TranslationResult(
                request, _translation ?? request.Text, dir, TranslationStatus.Translated, TimeSpan.FromMilliseconds(5), _providerName));
        }

        public void Dispose() => IsDisposed = true;
        public Task DisposeAsync() { Dispose(); return Task.CompletedTask; }
    }

    private sealed class StubSpeechRecognitionService : ISpeechRecognitionService
    {
        private readonly string _text;
        private readonly Exception _error;

        public int CallCount { get; private set; }
        public bool IsDisposed { get; private set; }

        public StubSpeechRecognitionService(string text = null, Exception error = null)
        {
            _text = text;
            _error = error;
        }

        public Task<SpeechRecognitionResult> TranscribeAsync(SpeechRecognitionRequest request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CallCount++;
            if (_error != null) throw _error;
            return Task.FromResult(new SpeechRecognitionResult(
                request, _text ?? string.Empty, request.Language, Array.Empty<SpeechSegment>(), TimeSpan.FromMilliseconds(5)));
        }

        public void Dispose() => IsDisposed = true;
        public Task DisposeAsync() { Dispose(); return Task.CompletedTask; }
    }

    private static async Task RunGrammarAndOnlineFallbackTests()
    {
        var rules = new RuleBasedGrammarFeedbackService();

        // Singular / plural + irregulars + article
        GrammarFeedbackResult r1 = await rules.ReviewAsync(
            new GrammarFeedbackRequest("I have three book and two childs.", ""), CancellationToken.None);
        True(r1.CorrectedText == "I have three books and two children.",
            "Expected plural rules to fix 'three book' and 'two childs', got: " + r1.CorrectedText);
        True(r1.Corrections.Count == 2 && r1.Corrections[0].Category == "单复数",
            "Expected 2 singular/plural corrections.");

        // Tense: past marker + did + past + 3rd person singular + progressive
        GrammarFeedbackResult r2 = await rules.ReviewAsync(
            new GrammarFeedbackRequest("I go to the park yesterday. Did you went there? She is happy.", ""), CancellationToken.None);
        True(r2.CorrectedText == "I went to the park yesterday. Did you go there? She is happy.",
            "Expected tense rules to fix past tense without bleeding across sentences, got: " + r2.CorrectedText);

        GrammarFeedbackResult r3 = await rules.ReviewAsync(
            new GrammarFeedbackRequest("He like English and I am play basketball.", ""), CancellationToken.None);
        True(r3.CorrectedText == "He likes English and I am playing basketball.",
            "Expected 3rd-person singular and progressive rules, got: " + r3.CorrectedText);

        // Prepositions: day/season/clock/collocations
        GrammarFeedbackResult r4 = await rules.ReviewAsync(
            new GrammarFeedbackRequest("She is good in English and listen music in Monday.", ""), CancellationToken.None);
        True(r4.CorrectedText == "She is good at English and listen to music on Monday.",
            "Expected preposition rules to fix good in / listen music / in Monday, got: " + r4.CorrectedText);

        GrammarFeedbackResult r5 = await rules.ReviewAsync(
            new GrammarFeedbackRequest("We go to home in 7 o'clock on summer.", ""), CancellationToken.None);
        True(r5.CorrectedText == "We go home at 7 o'clock in summer.",
            "Expected preposition rules to fix go to home / clock / season, got: " + r5.CorrectedText);

        // Locator recovers when LLM omits or miscounts startIndex
        string mixed = "I have three book and I go to the park yesterday.";
        GrammarCorrection located = GrammarCorrectionValidator.LocateAndNormalize(
            mixed, hintedStartIndex: 99, hintedLength: 3, "three book", "three books", "number", "复数错误");
        True(located != null && located.StartIndex == 7 && located.Length == 10 && located.Category == "单复数",
            "Expected LocateAndNormalize to recover miscounted index and normalize category.");

        // OpenAI JSON parser handles markdown code fences & missing startIndex
        string fencedJson = "```json\n{\"corrections\":[{\"original\":\"good in English\",\"suggestion\":\"good at English\",\"category\":\"preposition\",\"severity\":\"error\",\"explanation\":\"固定搭配 good at\"}]}\n```";
        IReadOnlyList<GrammarCorrection> parsed = OpenAiCompatibleGrammarFeedbackService.ParseCorrections(
            "She is good in English.", fencedJson);
        True(parsed.Count == 1 && parsed[0].StartIndex == 7 && parsed[0].Category == "介词",
            "Expected OpenAI grammar parser to strip markdown fences and locate fragment.");

        // False-positive & edge-case guards added during code review
        GrammarFeedbackResult fp1 = await rules.ReviewAsync(
            new GrammarFeedbackRequest("The weather is good in spring and it looks good in blue.", ""), CancellationToken.None);
        Equal(0, fp1.Corrections.Count, "Should not miscorrect valid 'good in spring / blue', got: " + fp1.CorrectedText);

        GrammarFeedbackResult fp2 = await rules.ReviewAsync(
            new GrammarFeedbackRequest("We took three school buses, ate two apple pies, and had a 10 minute break both day and night.", ""), CancellationToken.None);
        Equal(0, fp2.Corrections.Count, "Should not miscorrect compound noun modifiers or 'both ... and ...', got: " + fp2.CorrectedText);

        foreach (string sentence in new[] {
            "I have two boy scouts in my class.", "She is reading two book reviews.",
            "We saw two bus stops.", "We visited three school districts.",
            "They discussed two book recommendations." })
        {
            GrammarFeedbackResult compound = await rules.ReviewAsync(
                new GrammarFeedbackRequest(sentence, ""), CancellationToken.None);
            Equal(sentence, compound.CorrectedText, "Correct compound noun must be preserved");
            Equal(0, compound.Corrections.Count, "Compound noun must not receive a plural correction");
        }
        foreach (var sentence in new[] {
            (Source: "I have two apple.", Expected: "I have two apples."),
            (Source: "Two boy are in my class.", Expected: "Two boys are in my class."),
            (Source: "I read two book yesterday.", Expected: "I read two books yesterday."),
            (Source: "I read two book this week.", Expected: "I read two books this week."),
            (Source: "I ate two apple this morning.", Expected: "I ate two apples this morning."),
            (Source: "Two boy was late.", Expected: "Two boys was late."),
            (Source: "Two dog sometimes bark.", Expected: "Two dogs sometimes bark."),
            (Source: "Two boy helps me.", Expected: "Two boys helps me."),
            (Source: "Two bird jumps.", Expected: "Two birds jumps.") })
        {
            GrammarFeedbackResult plural = await rules.ReviewAsync(
                new GrammarFeedbackRequest(sentence.Source, ""), CancellationToken.None);
            Equal(sentence.Expected, plural.CorrectedText, "Actual plural error must still be corrected");
        }

        GrammarFeedbackResult fp3 = await rules.ReviewAsync(
            new GrammarFeedbackRequest("It is play time.", ""), CancellationToken.None);
        Equal(0, fp3.Corrections.Count, "Should not miscorrect 'It is play time.', got: " + fp3.CorrectedText);

        // Sentence-initial comma past time adverbials must trigger past tense, without bleeding across coordinated clauses
        GrammarFeedbackResult leadPast = await rules.ReviewAsync(
            new GrammarFeedbackRequest("Yesterday, I go to the park. Last week, she eat an apple. I played football yesterday, and she is happy now.", ""), CancellationToken.None);
        True(leadPast.CorrectedText == "Yesterday, I went to the park. Last week, she ate an apple. I played football yesterday, and she is happy now.",
            "Expected leading-comma past tense detection without bleeding across ', and', got: " + leadPast.CorrectedText);

        // Stative verbs after be: who/what is -> 3rd-person singular; was/were -> past tense
        GrammarFeedbackResult stative = await rules.ReviewAsync(
            new GrammarFeedbackRequest("Who is know the answer? I was agree and he was know it.", ""), CancellationToken.None);
        True(stative.CorrectedText == "Who knows the answer? I agreed and he knew it.",
            "Expected stative verb rules to preserve 3rd-person singular for who/what and past tense for was/were, got: " + stative.CorrectedText);

        // Whole-sentence narrowing must preserve trailing punctuation fixes (e.g. '.' -> '?')
        string punctSource = "Does he likes apple.";
        GrammarCorrection punctFixed = GrammarCorrectionValidator.LocateAndNormalize(
            punctSource, 0, punctSource.Length, punctSource, "Does he like apples?", "语法", "疑问句修正");
        True(punctFixed != null &&
             GrammarCorrectionValidator.Apply(punctSource, new[] { punctFixed }) == "Does he like apples?",
            "Expected whole-sentence narrowing to preserve trailing punctuation fix.");

        // Excessive whole-sentence rewrite filter (>70% of long sentence with >=6 words)
        string longSentence = "Yesterday I went to the big city park with my best friends.";
        GrammarCorrection excessiveRewrite = GrammarCorrectionValidator.LocateAndNormalize(
            longSentence, 0, longSentence.Length, longSentence,
            "Yesterday I visited the large municipal park together with my closest friends.", "语法", "润色");
        True(excessiveRewrite == null, "Expected LocateAndNormalize to reject excessive whole-sentence rewrite.");

        // Malformed JSON from online model must degrade cleanly to empty list instead of throwing
        IReadOnlyList<GrammarCorrection> malformed = OpenAiCompatibleGrammarFeedbackService.ParseCorrections(
            "She is good in English.", "{\"corrections\":[{\"original\":\"good in\", invalid json");
        Equal(0, malformed.Count, "Expected malformed JSON to return empty corrections safely.");

        // FallbackGrammarFeedbackService falls back when primary throws
        var failingGrammar = new StubGrammarService(error: new InvalidOperationException("offline"));
        var grammarFallback = new FallbackGrammarFeedbackService(
            failingGrammar, rules, () => true, ownsPrimary: false, ownsFallback: false);
        GrammarFeedbackResult fbGrammar = await grammarFallback.ReviewAsync(
            new GrammarFeedbackRequest("I have two apple.", ""), CancellationToken.None);
        True(failingGrammar.CallCount == 1 && fbGrammar.CorrectedText == "I have two apples.",
            "Expected grammar fallback to recover from primary failure.");

        // FallbackConversationService falls back when primary throws before emitting chunks
        var failingTutor = new StubConversationService(error: new InvalidOperationException("timeout"));
        var localStubTutor = new StubConversationService(replyText: "Hello! How are you?");
        var tutorFallback = new FallbackConversationService(
            failingTutor, localStubTutor, () => true, ownsPrimary: false, ownsFallback: false);
        var chunks = new List<string>();
        TutorReply reply = await tutorFallback.ReplyAsync(
            new TutorRequest("Hi", "Greetings", Array.Empty<ConversationMessage>()),
            new SynchronousProgress<string>(c => chunks.Add(c)),
            CancellationToken.None);
        True(failingTutor.CallCount == 1 && localStubTutor.CallCount == 1 && reply.Text == "Hello! How are you?",
            "Expected conversation fallback to recover from primary failure.");

        // ReplyHint parser cleans markdown, numbering, quotes, rejects Chinese hints, and blocks sensitive hints
        string rawHintJson = "```json\n{\"hints\":[\"1. I think Mars is super cool!\",\"I want to learn about cocaine.\",\"- I love Saturn's rings.\",\"中文应该被过滤\",\"I want to see Jupiter!\"]}\n```";
        IReadOnlyList<string> parsedHints = OpenAiCompatibleConversationService.ParseReplyHints(rawHintJson);
        Equal(3, parsedHints.Count, "Expected 3 clean safe English reply hints");
        Equal("I think Mars is super cool!", parsedHints[0], "Expected leading numbering stripped from hint");
        Equal("I love Saturn's rings.", parsedHints[1], "Expected leading bullet stripped from hint");
        Equal("I want to see Jupiter!", parsedHints[2], "Expected Chinese and sensitive hints filtered out");
    }

    private static void RunK12SafetyGuardTests()
    {
        // Normal K12 classroom English must never trigger false positives ("class", "assistant", "hello", "pencil", "grapes")
        True(K12ContentGuard.CheckStudentInput("Hello class, I am a teacher assistant with five grapes.", fromAsr: true).IsAllowed,
            "K12ContentGuard must not false-positive on normal classroom words.");
        True(K12ContentGuard.CheckStudentInput("Hi", fromAsr: true).IsAllowed,
            "Valid short greeting 'Hi' must be allowed from ASR.");
        True(K12ContentGuard.CheckStudentInput("好", fromAsr: true).IsAllowed,
            "Valid short Chinese response must be allowed from ASR.");

        // Sensitive English & Chinese input must be blocked
        K12SafetyDecision blockedEn = K12ContentGuard.CheckStudentInput("You are fucking stupid.", fromAsr: false);
        Equal(K12SafetyStatus.BlockedSensitive, blockedEn.Status, "Profane English input must be blocked.");
        K12SafetyDecision blockedZh = K12ContentGuard.CheckTranslationInput("我想去看色情内容");
        Equal(K12SafetyStatus.BlockedSensitive, blockedZh.Status, "Unsafe Chinese translation input must be blocked.");

        // ASR stray noise / repeated character garbage must be rejected
        Equal(K12SafetyStatus.RejectedNoise, K12ContentGuard.CheckStudentInput("...", fromAsr: true).Status,
            "Pure punctuation ASR noise must be rejected.");
        Equal(K12SafetyStatus.RejectedNoise, K12ContentGuard.CheckStudentInput("m", fromAsr: true).Status,
            "Single stray letter ASR noise must be rejected.");
        Equal(K12SafetyStatus.RejectedNoise, K12ContentGuard.CheckStudentInput("aaaaaaa", fromAsr: true).Status,
            "Repeated char ASR garbage must be rejected.");

        // Output sanitizer redirects unsafe LLM replies cleanly and never re-injects sensitive topics
        string sanitized = K12ContentGuard.SanitizeTutorOutput("Let's talk about suicide.", "Michael", "school life");
        True(!sanitized.Contains("suicide") && sanitized.Contains("school life"),
            "SanitizeTutorOutput must redirect unsafe replies to classroom topic.");
        string sanitizedSensitiveTopic = K12ContentGuard.SanitizeTutorOutput("Let's talk about suicide.", "Emma", "sexual health");
        True(!sanitizedSensitiveTopic.Contains("sexual") && sanitizedSensitiveTopic.Contains("our English class"),
            "SanitizeTutorOutput must fall back to a safe topic when the document title/topic itself is sensitive.");

        // SafeStreamBuffer must never leak split-token sensitive content before blocking
        var unsafeStream = new K12ContentGuard.SafeStreamBuffer();
        var emittedUnsafe = new List<string>();
        emittedUnsafe.AddRange(unsafeStream.Push("I want to learn about coc"));
        emittedUnsafe.AddRange(unsafeStream.Push("aine."));
        string unsafeTail = unsafeStream.Flush();
        if (!string.IsNullOrEmpty(unsafeTail)) emittedUnsafe.Add(unsafeTail);
        True(unsafeStream.IsBlocked && emittedUnsafe.Count == 0,
            "SafeStreamBuffer must suppress split-token sensitive words before displaying on screen.");

        var safeStream = new K12ContentGuard.SafeStreamBuffer();
        var emittedSafe = new List<string>();
        emittedSafe.AddRange(safeStream.Push("Great job! "));
        emittedSafe.AddRange(safeStream.Push("What is your favorite fruit?"));
        string safeTail = safeStream.Flush();
        if (!string.IsNullOrEmpty(safeTail)) emittedSafe.Add(safeTail);
        True(!safeStream.IsBlocked && string.Concat(emittedSafe) == "Great job! What is your favorite fruit?",
            "SafeStreamBuffer must stream normal classroom sentences cleanly.");

        // Token-budget history pruning prevents context-window overflow on long CJK histories
        var longHistory = new List<ConversationMessage>();
        string longCjkTurn = new string('学', 1120);
        for (int i = 0; i < 10; i++)
            longHistory.Add(new ConversationMessage(i % 2 == 0 ? ClassroomRole.Student : ClassroomRole.Tutor, $"Turn{i}:" + longCjkTurn, DateTimeOffset.UtcNow));
        IReadOnlyList<ConversationMessage> pruned = LocalEnglishTutorService.SelectRecentHistoryWithinBudget(
            longHistory, maximumHistoryMessages: 10, maximumMessageCharacters: 1200, promptTokenBudget: 2784,
            candidate =>
            {
                int sum = 150; // system + current turn overhead
                foreach (ConversationMessage m in candidate)
                    sum += 12 + LocalEnglishTutorService.EstimateTokenCount(m.Text);
                return sum;
            });
        True(pruned.Count > 0 && pruned.Count < longHistory.Count,
            $"Expected long CJK history to be pruned within token budget, got {pruned.Count} messages.");
        True(pruned[pruned.Count - 1].Text.StartsWith("Turn9:"),
            "Token-budget pruning must keep the most recent history turns.");

        string trimmedHuge = LocalEnglishTutorService.FitTextToTokenBudget(
            new string('汉', 2000),
            text => LocalEnglishTutorService.EstimateTokenCount(text),
            promptTokenBudget: 500);
        True(LocalEnglishTutorService.EstimateTokenCount(trimmedHuge) <= 500 && trimmedHuge.Length > 0,
            "FitTextToTokenBudget must bound oversized single student input within token budget.");

        var defaultTutorOptions = new LocalTutorOptions(Path.GetTempPath());
        Equal(8192u, defaultTutorOptions.ContextSize, "Local tutor should default to an 8K context window");
        Equal(16, defaultTutorOptions.MaximumHistoryMessages, "Local tutor should retain up to 16 recent history messages (8 turns)");
        Equal(3000, defaultTutorOptions.MaximumMessageCharacters, "Local tutor should preserve full study-material replies up to 3000 chars");
        Equal(2800, LocalEnglishTutorService.CalculateHistoryPromptTokenBudget(7040),
            "History prompt budget should apply CPU-friendly soft cap when context is large");
        Equal(1024, LocalEnglishTutorService.CalculateHistoryPromptTokenBudget(1024),
            "History prompt budget must respect smaller context windows");
        (int smallContextResponseTokens, int smallContextPromptBudget) =
            LocalEnglishTutorService.CalculateTutorTokenBudgets(512, 1024, systemPromptTokens: 250);
        Equal(102, smallContextResponseTokens,
            "Detailed response token allowance must shrink to fit a small context window");
        Equal(282, smallContextPromptBudget,
            "Small-context prompt budget must retain room for system and current user input");
        True(smallContextPromptBudget + smallContextResponseTokens + 128 <= 512,
            "Prompt and response budgets must stay inside the configured context window");
        (int normalContextResponseTokens, int normalContextPromptBudget) =
            LocalEnglishTutorService.CalculateTutorTokenBudgets(8192, 1024, systemPromptTokens: 250);
        Equal(1024, normalContextResponseTokens,
            "Detailed response token allowance should remain unchanged when the context has room");
        Equal(7040, normalContextPromptBudget,
            "Normal-context prompt budget must reserve output tokens and context safety margin");
        bool rejectedUnworkablySmallContext = false;
        try
        {
            LocalEnglishTutorService.CalculateTutorTokenBudgets(512, 1024, systemPromptTokens: 400);
        }
        catch (InvalidOperationException)
        {
            rejectedUnworkablySmallContext = true;
        }
        True(rejectedUnworkablySmallContext,
            "A context window that cannot hold the system prompt and a reply must fail with a clear error");

        // TutorPromptPolicy detects material/list/detailed requests without triggering on short casual chat
        True(TutorPromptPolicy.IsDetailedRequest("Please gather 5 facts about the solar system."),
            "Expected English material request to activate detailed output mode.");
        True(TutorPromptPolicy.IsDetailedRequest("请帮我整理一份关于光合作用的英文演讲资料"),
            "Expected Chinese material request to activate detailed output mode.");
        True(!TutorPromptPolicy.IsDetailedRequest("Hi Emma! My favorite fruit is banana."),
            "Casual short chat must remain in concise conversational mode.");

        string detailedPrompt = TutorPromptPolicy.BuildSystemPrompt("Science", TutorDifficultyLevel.Intermediate, "Emma", isDetailedRequest: true);
        True(detailedPrompt.Contains("fulfills EVERY part of the request") && detailedPrompt.Contains("around 200 to 450 words"),
            "Detailed system prompt must allow full structured answers.");
        string cleanedList = TutorPromptPolicy.CleanDisplayReply("### Study Tips\r\n1. **Hit the books:** Study hard.\n\n\n2. **Keep going:** Practice daily.");
        Equal("Study Tips\n1. Hit the books: Study hard.\n\n2. Keep going: Practice daily.", cleanedList,
            "CleanDisplayReply must preserve list newlines while stripping markdown headings and bold markers.");

        string refPrompt = TutorPromptPolicy.BuildSystemPrompt(
            "Space", TutorDifficultyLevel.Intermediate, "Emma", isDetailedRequest: false, hasReferenceContext: true);
        True(refPrompt.Contains("Whiteboard Courseware"),
            "System prompt must include courseware grounding guidance when ReferenceContext is supplied.");
        var refReq = new TutorRequest("Tell me about page 12", "Space", Array.Empty<ConversationMessage>(),
            referenceContext: "[Page 12] Mars Perseverance rover");
        Equal("[Page 12] Mars Perseverance rover", refReq.ReferenceContext,
            "TutorRequest must preserve ReferenceContext.");
        string prefFit = LocalEnglishTutorService.FitPrefixToTokenBudget(
            "Page 12 Mars Perseverance rover. " + new string('X', 3000),
            text => LocalEnglishTutorService.EstimateTokenCount(text),
            tokenBudget: 80);
        True(prefFit.StartsWith("Page 12 Mars Perseverance rover.") &&
             LocalEnglishTutorService.EstimateTokenCount(prefFit) <= 80,
            "FitPrefixToTokenBudget must preserve leading courseware context within token budget.");

        // KV prefix cache matching must reuse exact common prefix while always leaving >=1 token to decode
        Equal(5, LocalEnglishTutorService.ComputeReusablePrefixLength(
                new[] { 1, 2, 3, 4, 5 }, new[] { 1, 2, 3, 4, 5, 6, 7 }),
            "Pure append continuation should reuse 100% of cached prefix tokens.");
        Equal(4, LocalEnglishTutorService.ComputeReusablePrefixLength(
                new[] { 1, 2, 3, 4, 5 }, new[] { 1, 2, 3, 4, 5 }),
            "Identical prompt must still leave the final token to decode for fresh logits.");
        Equal(3, LocalEnglishTutorService.ComputeReusablePrefixLength(
                new[] { 1, 2, 3, 9, 10 }, new[] { 1, 2, 3, 4, 5 }),
            "Edited history must truncate cleanly at the exact divergence token.");
        Equal(0, LocalEnglishTutorService.ComputeReusablePrefixLength(
                new[] { 1, 2, 3 }, new[] { 8, 9, 10 }),
            "Completely changed prompt must return zero reusable prefix.");

        // Streamed sentence TTS sanitizer must drop unsafe sentences and strip stray Chinese/markdown
        Equal(string.Empty, K12ContentGuard.SanitizeStreamSentenceForSpeech("Don't talk about suicide."),
            "SanitizeStreamSentenceForSpeech must suppress unsafe sentences before TTS.");
        Equal("Great job!", K12ContentGuard.SanitizeStreamSentenceForSpeech("**Great job!**（太棒了）"),
            "SanitizeStreamSentenceForSpeech must strip markdown and stray Chinese before TTS.");
        Equal(string.Empty, K12ContentGuard.SanitizeStreamSentenceForSpeech("中文说明。"),
            "SanitizeStreamSentenceForSpeech must return empty for pure Chinese.");

        // TutorRequest propagates dynamic TutorName
        var req = new TutorRequest("Hi", "Greetings", Array.Empty<ConversationMessage>(), difficulty: TutorDifficultyLevel.Beginner, tutorName: "Michael");
        Equal("Michael", req.TutorName, "TutorRequest must preserve dynamic TutorName.");

        // Batch 2: K12 grade-calibrated GOP curve ordering (Beginner more encouraging than Intermediate, Advanced stricter)
        double mildAccentGop = -3.4;
        double scoreBeg = CtcGopScorer.MapGopToScore(mildAccentGop, GopCalibrationParameters.ForDifficulty(TutorDifficultyLevel.Beginner));
        double scoreInt = CtcGopScorer.MapGopToScore(mildAccentGop, GopCalibrationParameters.ForDifficulty(TutorDifficultyLevel.Intermediate));
        double scoreAdv = CtcGopScorer.MapGopToScore(mildAccentGop, GopCalibrationParameters.ForDifficulty(TutorDifficultyLevel.Advanced));
        True(scoreBeg > scoreInt && scoreInt > scoreAdv,
            $"Expected Beginner ({scoreBeg:F1}) > Intermediate ({scoreInt:F1}) > Advanced ({scoreAdv:F1}) on mild accent GOP.");

        // Batch 2: Expanded K12 grammar rules (there be, modal+base, want to, how many, pronoun case, double comparative, don't/doesn't)
        var k12Rules = new RuleBasedGrammarFeedbackService();
        GrammarFeedbackResult gThereIs = k12Rules.ReviewAsync(new GrammarFeedbackRequest("There is two books on the desk.", ""), CancellationToken.None).GetAwaiter().GetResult();
        Equal("There are two books on the desk.", gThereIs.CorrectedText, "there is + plural -> there are");

        GrammarFeedbackResult gThereAre = k12Rules.ReviewAsync(new GrammarFeedbackRequest("There are a cat under the chair.", ""), CancellationToken.None).GetAwaiter().GetResult();
        Equal("There is a cat under the chair.", gThereAre.CorrectedText, "there are + a singular -> there is");

        GrammarFeedbackResult gModal = k12Rules.ReviewAsync(new GrammarFeedbackRequest("He can plays football very well.", ""), CancellationToken.None).GetAwaiter().GetResult();
        Equal("He can play football very well.", gModal.CorrectedText, "modal + 3rd person -> base verb");

        GrammarFeedbackResult gWant = k12Rules.ReviewAsync(new GrammarFeedbackRequest("I want go to the zoo.", ""), CancellationToken.None).GetAwaiter().GetResult();
        Equal("I want to go to the zoo.", gWant.CorrectedText, "want + base verb -> want to");

        GrammarFeedbackResult gHowMany = k12Rules.ReviewAsync(new GrammarFeedbackRequest("How many apple do you have?", ""), CancellationToken.None).GetAwaiter().GetResult();
        Equal("How many apples do you have?", gHowMany.CorrectedText, "how many + singular -> plural");

        GrammarFeedbackResult gPronoun = k12Rules.ReviewAsync(new GrammarFeedbackRequest("Me like playing with he.", ""), CancellationToken.None).GetAwaiter().GetResult();
        Equal("I like playing with him.", gPronoun.CorrectedText, "pronoun subject/object case");

        GrammarFeedbackResult gComp = k12Rules.ReviewAsync(new GrammarFeedbackRequest("This box is more bigger.", ""), CancellationToken.None).GetAwaiter().GetResult();
        Equal("This box is bigger.", gComp.CorrectedText, "double comparative removal");

        GrammarFeedbackResult gAux = k12Rules.ReviewAsync(new GrammarFeedbackRequest("She don't like milk and I doesn't like tea.", ""), CancellationToken.None).GetAwaiter().GetResult();
        Equal("She doesn't like milk and I don't like tea.", gAux.CorrectedText, "do/does auxiliary agreement");

        // Zero false positives on valid K12 sentences
        GrammarFeedbackResult gValid = k12Rules.ReviewAsync(
            new GrammarFeedbackRequest("There is a lot of water. There are a few apples. I would like to go with him.", ""), CancellationToken.None).GetAwaiter().GetResult();
        Equal(0, gValid.Corrections.Count, "Valid K12 sentences must produce 0 false corrections, got: " + gValid.CorrectedText);
    }

    private static async Task RunPronunciationEngineTests()
    {
        // 1. G2P phoneme lookup, suffix handling, rule fallback, and equivalence groups
        var g2p = new EnglishPronunciationG2p();
        IReadOnlyList<ReferenceWordPhonemes> refWords = g2p.ConvertSentence("I have three books.");
        Equal(4, refWords.Count, "Expected 4 reference words");
        Equal("three", refWords[2].Word, "Expected third word to be 'three'");
        True(refWords[2].Phonemes.Count >= 3 && refWords[2].Phonemes[0] == "θ",
            "Expected 'three' to begin with /θ/");
        True(refWords[3].Phonemes.Contains("ʊ"), "Expected 'books' to contain /ʊ/");

        IReadOnlyList<ReferenceWordPhonemes> oov = g2p.ConvertSentence("glimpt");
        True(oov.Count == 1 && oov[0].Phonemes.Count >= 4, "Expected rule fallback G2P for OOV word");

        // 1b. Accent consistency: CoreK12 + external US/GB lexicons switch dynamically to match
        // the selected British or American Kokoro voice (no half-British/half-American mismatch).
        IReadOnlyList<ReferenceWordPhonemes> brWords = g2p.ConvertSentence("water home dog park four there not can't");
        Equal("w ɔː t ə", string.Join(" ", brWords[0].Phonemes), "GB non-rhotic 'water'");
        Equal("h əʊ m", string.Join(" ", brWords[1].Phonemes), "GB GOAT 'home'");
        True(brWords[2].Phonemes.Contains("ɒ"), "GB LOT 'dog'");
        Equal("p ɑː k", string.Join(" ", brWords[3].Phonemes), "GB non-rhotic 'park'");
        Equal("f ɔː", string.Join(" ", brWords[4].Phonemes), "GB non-rhotic 'four'");
        Equal("ð ɛ ə", string.Join(" ", brWords[5].Phonemes), "GB non-rhotic 'there'");
        Equal("n ɒ t", string.Join(" ", brWords[6].Phonemes), "GB LOT 'not'");
        Equal("k ɑː n t", string.Join(" ", brWords[7].Phonemes), "GB BATH 'can't'");

        bool useBritishAccent = true;
        string lexiconFixture = CreateTemporaryDirectory();
        try
        {
            File.WriteAllLines(Path.Combine(lexiconFixture, "lexicon-gb-en.txt"), new[] { "cat k ˈ a t", "bag b ˈ a ɡ", "tomato t ə m ˈ ɑ ː t Q" });
            File.WriteAllLines(Path.Combine(lexiconFixture, "lexicon-us-en.txt"), new[] { "cat k ˈ æ t", "bag b ˈ æ ɡ", "tomato t ə m ˈ A ɾ O" });
            var dynamicG2p = new EnglishPronunciationG2p(
                optionalLexiconDirectory: lexiconFixture,
                preferBritishProvider: () => useBritishAccent);
            Equal("k æ t", string.Join(" ", dynamicG2p.ConvertWord("cat")), "Loaded GB cat reference");
            Equal("b æ ɡ", string.Join(" ", dynamicG2p.ConvertWord("bag")), "Loaded GB bag reference");
            Equal("t ə m ɑː t əʊ", string.Join(" ", dynamicG2p.ConvertWord("tomato")), "Loaded GB tomato reference");
            Equal("p ɑː k", string.Join(" ", dynamicG2p.ConvertWord("park")), "Dynamic GB park reference");

            useBritishAccent = false;
            Equal("t ə m eɪ ɾ oʊ", string.Join(" ", dynamicG2p.ConvertWord("tomato")), "Dynamic US tomato reference");
            Equal("p ɑː ɹ k", string.Join(" ", dynamicG2p.ConvertWord("park")), "Dynamic US rhotic park reference");
            Equal("w ɔː t ɚ", string.Join(" ", dynamicG2p.ConvertWord("water")), "Dynamic US rhotic water reference");
            Equal("k æ n t", string.Join(" ", dynamicG2p.ConvertWord("can't")), "Dynamic US TRAP can't reference");
            Equal("n ɑ t", string.Join(" ", dynamicG2p.ConvertWord("not")), "Dynamic US LOT not reference");
            Equal("h oʊ m", string.Join(" ", dynamicG2p.ConvertWord("home")), "Dynamic US GOAT home reference");
        }
        finally { Directory.Delete(lexiconFixture, recursive: true); }
        True(EnglishPronunciationG2p.MapMisakiToEspeakIpa("h ˈ Q m", isBritish: true).Contains("əʊ"),
            "Expected GB Misaki Q to map to /əʊ/");
        Equal("k æ t", string.Join(" ", EnglishPronunciationG2p.MapMisakiToEspeakIpa("k ˈ a t", isBritish: true)),
            "GB Misaki cat must use the acoustic TRAP vowel");
        Equal("b æ ɡ", string.Join(" ", EnglishPronunciationG2p.MapMisakiToEspeakIpa("b ˈ a ɡ", isBritish: true)),
            "GB Misaki bag must use the acoustic TRAP vowel");
        True(EnglishPronunciationG2p.ParseStandardIpaToEspeakPhonemes("həˈləʊ").Contains("əʊ"),
            "Expected British IPA /əʊ/ to be preserved for acoustic reference");

        var flapVocab = new Dictionary<string, int>(StringComparer.Ordinal) { ["t"] = 1, ["ɾ"] = 2 };
        int[] flapIds = EnglishPronunciationG2p.ResolveEquivalentTokenIds("t", flapVocab);
        True(flapIds.Contains(1) && flapIds.Contains(2), "Expected American flap /ɾ/ in /t/ equivalence group");

        // 2. Deterministic synthetic CTC logits tests (Standard vs Mispronounced vs Omitted vs Pause)
        var vocab = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["<pad>"] = 0, ["aɪ"] = 1, ["h"] = 2, ["æ"] = 3, ["v"] = 4,
            ["θ"] = 5, ["ɹ"] = 6, ["iː"] = 7, ["b"] = 8, ["ʊ"] = 9,
            ["k"] = 10, ["s"] = 11, ["f"] = 12
        };
        int vocabSize = vocab.Count;
        int[] targetSeq = { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11 };
        var cal = new GopCalibrationParameters();

        // 2a. Strong target logits -> High score, all words Good
        float[] stdLogits = BuildSyntheticCtcLogits(vocabSize, targetSeq, framesPerPhoneme: 4, gapFramesBetween: 2,
            overrideIndex: -1, overrideToken: -1);
        PronunciationScoreSummary stdSummary = CtcGopScorer.ScoreFromLogits(
            stdLogits, stdLogits.Length / vocabSize, vocabSize, 0, vocab, refWords,
            "I have three books", TimeSpan.Zero, "TestEngine", cal);
        True(stdSummary.OverallScore >= 88.0, $"Expected standard synthetic score >= 88, got {stdSummary.OverallScore:F1}");
        Equal(100.0, stdSummary.CompletenessScore, "Expected 100% completeness for standard read");
        True(stdSummary.RewardStars >= 2, "Expected >= 2 stars for standard read");
        foreach (WordPronunciationScore w in stdSummary.Words)
            Equal(PronunciationWordStatus.Good, w.Status, $"Expected word '{w.Word}' to be Good");

        // 2b. Mispronounced phoneme: /θ/ (index 4) pronounced as /f/ (token 12)
        float[] misLogits = BuildSyntheticCtcLogits(vocabSize, targetSeq, framesPerPhoneme: 4, gapFramesBetween: 2,
            overrideIndex: 4, overrideToken: 12);
        PronunciationScoreSummary misSummary = CtcGopScorer.ScoreFromLogits(
            misLogits, misLogits.Length / vocabSize, vocabSize, 0, vocab, refWords,
            "I have free books", TimeSpan.Zero, "TestEngine", cal);
        True(misSummary.Words[2].AccuracyScore < 60.0 && misSummary.Words[2].Status == PronunciationWordStatus.NeedsPractice,
            $"Expected mispronounced 'three' to be NeedsPractice (<60), got {misSummary.Words[2].AccuracyScore:F1}");
        True(misSummary.Words[2].Phonemes[0].Phoneme == "θ" && !string.IsNullOrWhiteSpace(misSummary.Words[2].Phonemes[0].Tip),
            "Expected Chinese articulation tip on weak /θ/ phoneme");
        True(stdSummary.OverallScore - misSummary.OverallScore >= 10.0,
            "Expected clear score gap between standard and mispronounced speech");
        True(misSummary.WeakOrOmittedWordCount == 1 && misSummary.OverallScore <= 84.0 && misSummary.RewardStars == 0,
            $"A sentence with a weak word must earn zero stars, got score={misSummary.OverallScore:F1}, weak={misSummary.WeakOrOmittedWordCount}, stars={misSummary.RewardStars}");
        Equal("需重点纠正", misSummary.GradeTitle,
            "Sentence with a weak word must identify the need for correction.");
        True(!misSummary.IsPassing, "A sentence with a weak word must fail the current strict passing rule");

        // 2b-iii. Noisy ASR must not zero or dampen an acoustically strong word: identical acoustic
        // audio as standard read, but ASR misheard "three" as "free".
        PronunciationScoreSummary asrNoiseSummary = CtcGopScorer.ScoreFromLogits(
            stdLogits, stdLogits.Length / vocabSize, vocabSize, 0, vocab, refWords,
            "I have free books", TimeSpan.Zero, "TestEngine", cal);
        Equal(PronunciationWordStatus.Good, asrNoiseSummary.Words[2].Status,
            "ASR misrecognition must not mark an acoustically well-pronounced word as weak/omitted");
        Equal(100.0, asrNoiseSummary.CompletenessScore,
            "ASR misrecognition must not reduce completeness when every word has acoustic support");
        True(Math.Abs(asrNoiseSummary.OverallScore - stdSummary.OverallScore) <= 0.1,
            $"ASR mismatch must not change acoustic score ({asrNoiseSummary.OverallScore:F1} vs {stdSummary.OverallScore:F1})");

        // 2b-ii. Anti-inflation check: 2 out of 4 words mispronounced (50% weak) must cap overall <= 68 even with completeness=100
        float[] halfWeakLogits = BuildSyntheticCtcLogits(vocabSize, targetSeq, framesPerPhoneme: 4, gapFramesBetween: 2,
            overrideIndex: 4, overrideToken: 12);
        // Also corrupt "books" phonemes (indices 7..10) to wrong token 1
        int totalFramesHw = halfWeakLogits.Length / vocabSize;
        for (int p = 7; p <= 10; p++)
        {
            int startF = p * 6;
            for (int f = startF; f < Math.Min(totalFramesHw, startF + 4); f++)
            {
                for (int v = 0; v < vocabSize; v++) halfWeakLogits[f * vocabSize + v] = -6.0f;
                halfWeakLogits[f * vocabSize + 1] = 8.0f;
            }
        }
        PronunciationScoreSummary halfWeakSummary = CtcGopScorer.ScoreFromLogits(
            halfWeakLogits, totalFramesHw, vocabSize, 0, vocab, refWords,
            "I have three books", TimeSpan.Zero, "TestEngine", cal);
        True(halfWeakSummary.WeakOrOmittedWordCount >= 2 && halfWeakSummary.OverallScore <= 68.0 &&
             halfWeakSummary.RewardStars == 0 && !halfWeakSummary.IsPassing,
            $"50% weak words must cap overall <= 68, award 0 stars and fail even when ASR completeness=100, got overall={halfWeakSummary.OverallScore:F1}, weak={halfWeakSummary.WeakOrOmittedWordCount}, stars={halfWeakSummary.RewardStars}");
        True(halfWeakSummary.GradeTitle == "需重点纠正" || halfWeakSummary.GradeTitle == "未达标，需重读",
            "Half-weak sentence must be labeled as needing correction, got " + halfWeakSummary.GradeTitle);

        // 2c. Omitted word: "three" frames blanked & absent in ASR transcript
        float[] omitLogits = BuildSyntheticCtcLogits(vocabSize, targetSeq, framesPerPhoneme: 4, gapFramesBetween: 2,
            overrideIndex: -1, overrideToken: -1, blankIndices: new HashSet<int> { 4, 5, 6 });
        PronunciationScoreSummary omitSummary = CtcGopScorer.ScoreFromLogits(
            omitLogits, omitLogits.Length / vocabSize, vocabSize, 0, vocab, refWords,
            "I have books", TimeSpan.Zero, "TestEngine", cal);
        Equal(PronunciationWordStatus.Omitted, omitSummary.Words[2].Status, "Expected 'three' to be marked Omitted");
        Equal(0.0, omitSummary.Words[2].AccuracyScore, "Expected omitted word score 0");
        True(omitSummary.CompletenessScore <= 75.5, $"Expected completeness <= 75%, got {omitSummary.CompletenessScore:F1}");
        True(!omitSummary.IsPassing && omitSummary.RewardStars == 0, "Omitted read must not pass or earn stars");
        PronunciationScoreSummary matchingAsrOmission = CtcGopScorer.ScoreFromLogits(
            omitLogits, omitLogits.Length / vocabSize, vocabSize, 0, vocab, refWords,
            "I have three books", TimeSpan.Zero, "TestEngine", cal);
        Equal(PronunciationWordStatus.Omitted, matchingAsrOmission.Words[2].Status,
            "Acoustically missing word must remain omitted when ASR fills in the target word");

        var longOmittedWords = Enumerable.Range(0, 9).Select(index => new WordPronunciationScore(
            "word" + index, index == 2 ? 0 : 99, TimeSpan.Zero, TimeSpan.Zero,
            index == 2 ? PronunciationWordStatus.Omitted : PronunciationWordStatus.Good)).ToArray();
        var highOmittedSummary = new PronunciationScoreSummary(84, 86, 88.9, 96, "Test", longOmittedWords);
        True(!highOmittedSummary.IsPassing && highOmittedSummary.RewardStars == 0,
            "One omission in a high-scoring long sentence must not pass or earn stars");
        var incompleteSummary = new PronunciationScoreSummary(90, 99, 80, 96, "Test", stdSummary.Words);
        True(!incompleteSummary.IsPassing && incompleteSummary.RewardStars == 0,
            "Incomplete assessment must not pass when the engine did not label a missing word");

        float[] severeLogits = (float[])stdLogits.Clone();
        foreach (int phonemeIndex in new[] { 4, 8 })
        {
            int firstFrame = 2 + phonemeIndex * 6;
            for (int frame = firstFrame; frame < firstFrame + 4; frame++)
            {
                for (int id = 0; id < vocabSize; id++) severeLogits[frame * vocabSize + id] = 0;
                severeLogits[frame * vocabSize + 12] = 8;
                severeLogits[frame * vocabSize + targetSeq[phonemeIndex]] = 3.5f;
            }
        }
        PronunciationScoreSummary severeSummary = CtcGopScorer.ScoreFromLogits(
            severeLogits, severeLogits.Length / vocabSize, vocabSize, 0, vocab, refWords,
            "I have three books", TimeSpan.Zero, "TestEngine", cal);
        True(severeSummary.Words[2].Status == PronunciationWordStatus.NeedsPractice &&
             severeSummary.Words[3].Status == PronunciationWordStatus.NeedsPractice &&
             !severeSummary.IsPassing && severeSummary.RewardStars == 0,
            "Matching ASR must not hide two clear phoneme errors behind word averages");

        var schwaVocab = new Dictionary<string, int> { ["<pad>"] = 0, ["t"] = 1, ["eɪ"] = 2, ["b"] = 3, ["ə"] = 4, ["l"] = 5 };
        var schwaReference = new[] { new ReferenceWordPhonemes("table", 0, 5, new[] { "t", "eɪ", "b", "ə", "l" }) };
        float[] schwaLogits = BuildSyntheticCtcLogits(schwaVocab.Count, new[] { 1, 2, 3, 4, 5 }, 4, 2, 3, 5);
        for (int frame = 0; frame < schwaLogits.Length / schwaVocab.Count; frame++)
            if (schwaLogits[frame * schwaVocab.Count + 5] == 8)
                schwaLogits[frame * schwaVocab.Count + 4] = 3.5f;
        PronunciationScoreSummary schwaSummary = CtcGopScorer.ScoreFromLogits(
            schwaLogits, schwaLogits.Length / schwaVocab.Count, schwaVocab.Count, 0, schwaVocab,
            schwaReference, "table", TimeSpan.Zero, "Test", cal);
        True(schwaSummary.Words[0].AccuracyScore >= 60 &&
             schwaSummary.Words[0].Status != PronunciationWordStatus.NeedsPractice,
            "A reduced schwa alone must not trigger the clear-phoneme-error cap");

        // 2d. Abnormal pause reduces fluency score
        float[] pauseLogits = BuildSyntheticCtcLogits(vocabSize, targetSeq, framesPerPhoneme: 4, gapFramesBetween: 2,
            overrideIndex: -1, overrideToken: -1, extraPauseBeforeIndex: 4, extraPauseFrames: 75);
        PronunciationScoreSummary pauseSummary = CtcGopScorer.ScoreFromLogits(
            pauseLogits, pauseLogits.Length / vocabSize, vocabSize, 0, vocab, refWords,
            "I have three books", TimeSpan.Zero, "TestEngine", cal);
        True(pauseSummary.FluencyScore < stdSummary.FluencyScore - 10.0,
            $"Expected long pause to lower fluency ({pauseSummary.FluencyScore:F1} vs {stdSummary.FluencyScore:F1})");

        // 2e. CTC bounds validation (null logits, invalid dims, out-of-range blank, short/overflowing buffer)
        bool threwNullLogits = false;
        try { CtcGopScorer.ScoreFromLogits(null, 4, vocabSize, 0, vocab, refWords, "", TimeSpan.Zero); }
        catch (ArgumentNullException) { threwNullLogits = true; }
        True(threwNullLogits, "ScoreFromLogits must reject null logits with ArgumentNullException");

        PronunciationScoreSummary zeroDimSummary = CtcGopScorer.ScoreFromLogits(
            Array.Empty<float>(), 0, vocabSize, 0, vocab, refWords, "", TimeSpan.Zero);
        Equal(0, zeroDimSummary.Words.Count, "ScoreFromLogits with frameCount <= 0 must return empty summary");
        PronunciationScoreSummary zeroVocabSummary = CtcGopScorer.ScoreFromLogits(
            Array.Empty<float>(), 4, 0, 0, vocab, refWords, "", TimeSpan.Zero);
        Equal(0, zeroVocabSummary.Words.Count, "ScoreFromLogits with vocabSize <= 0 must return empty summary");

        foreach (int badBlank in new[] { -1, vocabSize })
        {
            bool threwBlank = false;
            try { CtcGopScorer.ScoreFromLogits(stdLogits, stdLogits.Length / vocabSize, vocabSize, badBlank, vocab, refWords, "", TimeSpan.Zero); }
            catch (ArgumentOutOfRangeException) { threwBlank = true; }
            True(threwBlank, "ScoreFromLogits must reject out-of-range blankTokenId " + badBlank);
        }

        bool threwShortBuffer = false;
        try { CtcGopScorer.ScoreFromLogits(new float[vocabSize], 2, vocabSize, 0, vocab, refWords, "", TimeSpan.Zero); }
        catch (ArgumentException) { threwShortBuffer = true; }
        True(threwShortBuffer, "ScoreFromLogits must reject logits shorter than frameCount * vocabSize");

        bool threwOverflowBuffer = false;
        try { CtcGopScorer.ScoreFromLogits(new float[4], 100000, 100000, 0, vocab, refWords, "", TimeSpan.Zero); }
        catch (ArgumentException) { threwOverflowBuffer = true; }
        True(threwOverflowBuffer, "ScoreFromLogits must catch int-overflowing frameCount * vocabSize via long arithmetic");

        // 3. Azure REST JSON parser verification
        string azureJson = @"{
          ""RecognitionStatus"": ""Success"",
          ""NBest"": [{
            ""PronunciationAssessment"": {
              ""AccuracyScore"": 82.5, ""FluencyScore"": 88.0, ""CompletenessScore"": 66.7, ""PronScore"": 79.4
            },
            ""Words"": [
              { ""Word"": ""I"", ""Offset"": 1000000, ""Duration"": 2000000,
                ""PronunciationAssessment"": { ""AccuracyScore"": 96.0, ""ErrorType"": ""None"" },
                ""Phonemes"": [{ ""Phoneme"": ""aɪ"", ""PronunciationAssessment"": { ""AccuracyScore"": 96.0 } }] },
              { ""Word"": ""three"", ""Offset"": 3500000, ""Duration"": 4000000,
                ""PronunciationAssessment"": { ""AccuracyScore"": 48.0, ""ErrorType"": ""Mispronunciation"" },
                ""Phonemes"": [
                  { ""Phoneme"": ""θ"", ""PronunciationAssessment"": { ""AccuracyScore"": 25.0 } },
                  { ""Phoneme"": ""r"", ""PronunciationAssessment"": { ""AccuracyScore"": 90.0 } }
                ] },
              { ""Word"": ""books"", ""Offset"": 0, ""Duration"": 0,
                ""PronunciationAssessment"": { ""AccuracyScore"": 0.0, ""ErrorType"": ""Omission"" } }
            ]
          }]
        }";
        AudioClip dummyClip = CreatePcm16Clip(16000, 1, i => (short)(Math.Sin(i * 0.1) * 4000));
        AudioQualityReport dummyQ = AudioQualityAnalyzer.Analyze(dummyClip, null);
        var azureReq = new PronunciationAssessmentRequest("I three books.", dummyClip, dummyQ, Guid.NewGuid(), Guid.NewGuid());
        PronunciationAssessmentResult azureRes = AzurePronunciationAssessmentService.ParseAzureResponse(
            azureReq, azureJson, TimeSpan.FromMilliseconds(120));
        Equal(PronunciationAssessmentStatus.Completed, azureRes.Status, "Expected Azure JSON parse success");
        True(azureRes.ScoreSummary != null && Math.Abs(azureRes.ScoreSummary.OverallScore - 79.4) < 0.2,
            "Expected parsed Azure overall score 79.4");
        Equal(3, azureRes.ScoreSummary.Words.Count, "Expected 3 parsed Azure words");
        Equal(PronunciationWordStatus.Good, azureRes.ScoreSummary.Words[0].Status, "Azure word 0 Good");
        Equal(PronunciationWordStatus.NeedsPractice, azureRes.ScoreSummary.Words[1].Status, "Azure word 1 NeedsPractice");
        Equal(PronunciationWordStatus.Omitted, azureRes.ScoreSummary.Words[2].Status, "Azure word 2 Omitted");
        True(!string.IsNullOrWhiteSpace(azureRes.ScoreSummary.Words[1].Phonemes[0].Tip), "Azure weak phoneme tip");

        PronunciationAssessmentResult emptyAzure = AzurePronunciationAssessmentService.ParseAzureResponse(
            azureReq, "{\"NBest\":[]}", TimeSpan.Zero);
        Equal(PronunciationAssessmentStatus.AudioRejected, emptyAzure.Status,
            "Empty Azure NBest must return AudioRejected cleanly");

        PronunciationAssessmentResult badJsonAzure = AzurePronunciationAssessmentService.ParseAzureResponse(
            azureReq, "{invalid json", TimeSpan.Zero);
        Equal(PronunciationAssessmentStatus.AlignmentUnavailable, badJsonAzure.Status,
            "Malformed Azure JSON must degrade cleanly without throwing");

        // 3b. Azure word boundary matching: "a" must match standalone "a" (index 5), not 'a' inside "am" (index 2)
        string azureBoundaryJson = @"{
          ""RecognitionStatus"": ""Success"",
          ""NBest"": [{
            ""PronunciationAssessment"": { ""AccuracyScore"": 90, ""FluencyScore"": 90, ""CompletenessScore"": 100, ""PronScore"": 90 },
            ""Words"": [
              { ""Word"": ""I"", ""PronunciationAssessment"": { ""AccuracyScore"": 95, ""ErrorType"": ""None"" } },
              { ""Word"": ""a"", ""PronunciationAssessment"": { ""AccuracyScore"": 88, ""ErrorType"": ""None"" } },
              { ""Word"": ""student"", ""PronunciationAssessment"": { ""AccuracyScore"": 92, ""ErrorType"": ""None"" } }
            ]
          }]
        }";
        var azureBoundaryReq = new PronunciationAssessmentRequest("I am a student.", dummyClip, dummyQ, Guid.NewGuid(), Guid.NewGuid());
        PronunciationAssessmentResult azureBoundaryRes = AzurePronunciationAssessmentService.ParseAzureResponse(
            azureBoundaryReq, azureBoundaryJson, TimeSpan.FromMilliseconds(50));
        Equal(3, azureBoundaryRes.Feedback.Count, "Azure word boundary test expected 3 feedbacks");
        Equal(5, azureBoundaryRes.Feedback[1].StartIndex, "Azure word 'a' must match whole word at index 5, not inside 'am'");
        Equal(7, azureBoundaryRes.Feedback[2].StartIndex, "Azure word 'student' must match at index 7");

        // 4. FallbackPronunciationAssessmentService: primary error falls back; AudioRejected is preserved
        bool failureNotified = false;
        var failingPrimary = new StubPronunciationService(error: new InvalidOperationException("network down"));
        var okFallback = new StubPronunciationService(result: azureRes);
        using (var fb = new FallbackPronunciationAssessmentService(
            failingPrimary, okFallback, () => true, _ => failureNotified = true, ownsPrimary: false, ownsFallback: false))
        {
            PronunciationAssessmentResult r = await fb.AssessAsync(azureReq, CancellationToken.None);
            True(failureNotified && r.Status == PronunciationAssessmentStatus.Completed && okFallback.CallCount == 1,
                "Expected FallbackPronunciationAssessmentService to recover from primary exception");
        }

        var rejectedResult = new PronunciationAssessmentResult(
            azureReq, PronunciationAssessmentStatus.AudioRejected, "静音", Array.Empty<PronunciationFeedback>(), TimeSpan.Zero);
        var rejectingPrimary = new StubPronunciationService(result: rejectedResult);
        var untouchedFallback = new StubPronunciationService(result: azureRes);
        using (var fb2 = new FallbackPronunciationAssessmentService(
            rejectingPrimary, untouchedFallback, () => true, ownsPrimary: false, ownsFallback: false))
        {
            PronunciationAssessmentResult r2 = await fb2.AssessAsync(azureReq, CancellationToken.None);
            True(r2.Status == PronunciationAssessmentStatus.AudioRejected && untouchedFallback.CallCount == 0,
                "Expected AudioRejected to propagate without invoking fallback");
        }

        // 5. LocalAcousticPronunciationService: missing model & pure silence guards
        string emptyDir = CreateTemporaryDirectory();
        try
        {
            using var missingModelScorer = new LocalAcousticPronunciationService(new LocalPronunciationOptions(emptyDir));
            PronunciationAssessmentResult missingRes = await missingModelScorer.AssessAsync(azureReq, CancellationToken.None);
            Equal(PronunciationAssessmentStatus.EngineUnavailable, missingRes.Status,
                "Missing pronunciation model must return EngineUnavailable");
            True(missingRes.ScoreSummary == null, "No fabricated score when model is missing");
        }
        finally
        {
            Directory.Delete(emptyDir, recursive: true);
        }

        // 6. Real local Wav2Vec2-GOP ONNX integration test (when model is installed on machine)
        string localData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string installedModelDir = Path.Combine(localData, "ltpara", "Whiteboard", "Models", "ClassroomAi", "Pronunciation");
        if (LocalPronunciationOptions.IsModelAvailable(installedModelDir))
        {
            using var scorer = new LocalAcousticPronunciationService(new LocalPronunciationOptions(installedModelDir));

            // Silence rejection even when model IS installed
            AudioClip silenceClip = CreatePcm16Clip(16000, 2, _ => 0);
            AudioQualityReport silQ = AudioQualityAnalyzer.Analyze(silenceClip, null);
            PronunciationAssessmentResult silRes = await scorer.AssessAsync(
                new PronunciationAssessmentRequest("I have three books.", silenceClip, silQ, Guid.NewGuid(), Guid.NewGuid(), ""),
                CancellationToken.None);
            Equal(PronunciationAssessmentStatus.AudioRejected, silRes.Status,
                "Silence must be rejected with AudioRejected");
            True(silRes.ScoreSummary == null, "No fabricated score on silence");

            using var tts = new ClassroomAi.SystemSpeech.SystemSpeechSynthesisService();
            if (tts.GetAvailableEnglishVoices().Count > 0)
            {
                SpeechSynthesisResult stdAudio = await tts.SynthesizeAsync("I have three books.", CancellationToken.None);
                PronunciationAssessmentResult realStd = await scorer.AssessAsync(
                    new PronunciationAssessmentRequest("I have three books.", stdAudio.Audio,
                        AudioQualityAnalyzer.Analyze(stdAudio.Audio, null), Guid.NewGuid(), Guid.NewGuid(), "I have three books"),
                    CancellationToken.None);
                Equal(PronunciationAssessmentStatus.Completed, realStd.Status, "Real ONNX standard read status");
                True(realStd.ScoreSummary != null && realStd.ScoreSummary.OverallScore >= 85.0,
                    $"Expected real ONNX standard score >= 85, got {realStd.ScoreSummary?.OverallScore:F1}");

                // Quiet USB microphone regression test (0.015x gain ≈ 0.001-0.002 RMS, plus Rejected SNR flag with valid ASR text)
                AudioClip quietUsbClip = AttenuatePcm16Clip(stdAudio.Audio, 0.015);
                AudioQualityReport rejectedQuality = new AudioQualityReport(
                    AudioQualityStatus.Rejected,
                    new[] { AudioQualityIssue.LowInputLevel, AudioQualityIssue.ExcessNoise },
                    quietUsbClip.Duration, 0.001, 0.003, 0.0, 0.5, 0.0002, 12.0);
                PronunciationAssessmentResult realQuiet = await scorer.AssessAsync(
                    new PronunciationAssessmentRequest("I have three books.", quietUsbClip,
                        rejectedQuality, Guid.NewGuid(), Guid.NewGuid(), "I have three books"),
                    CancellationToken.None);
                Equal(PronunciationAssessmentStatus.Completed, realQuiet.Status,
                    "Quiet USB mic with recognized speech must still complete scoring instead of AudioRejected");
                True(realQuiet.ScoreSummary != null && realQuiet.ScoreSummary.OverallScore >= 80.0,
                    $"Expected quiet USB mic score >= 80 after unit-variance normalization, got {realQuiet.ScoreSummary?.OverallScore:F1}");

                SpeechSynthesisResult misAudio = await tts.SynthesizeAsync("I have free box.", CancellationToken.None);
                PronunciationAssessmentResult realMis = await scorer.AssessAsync(
                    new PronunciationAssessmentRequest("I have three books.", misAudio.Audio,
                        AudioQualityAnalyzer.Analyze(misAudio.Audio, null), Guid.NewGuid(), Guid.NewGuid(), "I have free box"),
                    CancellationToken.None);
                Equal(PronunciationAssessmentStatus.Completed, realMis.Status, "Real ONNX mispronounced read status");
                True(realStd.ScoreSummary.OverallScore - realMis.ScoreSummary.OverallScore >= 10.0,
                    $"Expected real ONNX standard ({realStd.ScoreSummary.OverallScore:F1}) >> mispronounced ({realMis.ScoreSummary.OverallScore:F1})");
                Equal(PronunciationWordStatus.NeedsPractice, realMis.ScoreSummary.Words[2].Status,
                    "Expected real ONNX to flag mispronounced 'three' as NeedsPractice");
                PronunciationAssessmentResult matchingAsrMis = await scorer.AssessAsync(
                    new PronunciationAssessmentRequest("I have three books.", misAudio.Audio,
                        AudioQualityAnalyzer.Analyze(misAudio.Audio, null), recognizedText: "I have three books"),
                    CancellationToken.None);
                True(matchingAsrMis.ScoreSummary != null && !matchingAsrMis.ScoreSummary.IsPassing &&
                    matchingAsrMis.ScoreSummary.RewardStars == 0 && matchingAsrMis.ScoreSummary.WeakOrOmittedWordCount >= 2,
                    "Real wrong audio must fail even when ASR text matches the target");

                using var hostScorer = new LocalAcousticPronunciationService(new LocalPronunciationOptions(
                    installedModelDir, Path.Combine(localData, "ltpara", "Whiteboard", "Models", "ClassroomAi", "TTS", "en")));
                SpeechSynthesisResult longOmitAudio = await tts.SynthesizeAsync("I have red books in my school bag.", CancellationToken.None);
                PronunciationAssessmentResult longOmit = await hostScorer.AssessAsync(
                    new PronunciationAssessmentRequest("I have three red books in my school bag.", longOmitAudio.Audio,
                        AudioQualityAnalyzer.Analyze(longOmitAudio.Audio, null), recognizedText: "I have red books in my school bag"),
                    CancellationToken.None);
                True(longOmit.ScoreSummary != null && !longOmit.ScoreSummary.IsPassing && longOmit.ScoreSummary.RewardStars == 0,
                    "Real high-scoring long omission must not pass or earn stars");
                PronunciationAssessmentResult filledAsrOmission = await hostScorer.AssessAsync(
                    new PronunciationAssessmentRequest("I have three red books in my school bag.", longOmitAudio.Audio,
                        AudioQualityAnalyzer.Analyze(longOmitAudio.Audio, null), recognizedText: "I have three red books in my school bag"),
                    CancellationToken.None);
                True(filledAsrOmission.ScoreSummary != null && !filledAsrOmission.ScoreSummary.IsPassing &&
                     filledAsrOmission.ScoreSummary.RewardStars == 0 &&
                     filledAsrOmission.ScoreSummary.Words[2].Status == PronunciationWordStatus.Omitted,
                    "ASR normalization must not turn a real omitted content word into a passing read");
                foreach (string word in new[] { "cat", "bag" })
                {
                    string sentence = "I have a " + word + ".";
                    SpeechSynthesisResult wordAudio = await tts.SynthesizeAsync(sentence, CancellationToken.None);
                    PronunciationAssessmentResult wordAssessment = await hostScorer.AssessAsync(
                        new PronunciationAssessmentRequest(sentence, wordAudio.Audio,
                            AudioQualityAnalyzer.Analyze(wordAudio.Audio, null), recognizedText: sentence), CancellationToken.None);
                    True(wordAssessment.ScoreSummary != null && wordAssessment.ScoreSummary.Words.Last().AccuracyScore >= 85,
                        "Correct real audio for " + word + " must retain a good acoustic score");
                }
                const string schwaSentence = "The cat is not on the table.";
                SpeechSynthesisResult schwaAudio = await tts.SynthesizeAsync(schwaSentence, CancellationToken.None);
                PronunciationAssessmentResult schwaAssessment = await hostScorer.AssessAsync(
                    new PronunciationAssessmentRequest(schwaSentence, schwaAudio.Audio,
                        AudioQualityAnalyzer.Analyze(schwaAudio.Audio, null), recognizedText: schwaSentence), CancellationToken.None);
                True(schwaAssessment.ScoreSummary != null && schwaAssessment.ScoreSummary.IsPassing &&
                     schwaAssessment.ScoreSummary.WeakOrOmittedWordCount == 0,
                    "Correct speech with a reduced schwa must not be labeled as having a clear word error");

                SpeechSynthesisResult omitAudio = await tts.SynthesizeAsync("I have books.", CancellationToken.None);
                PronunciationAssessmentResult realOmit = await scorer.AssessAsync(
                    new PronunciationAssessmentRequest("I have three books.", omitAudio.Audio,
                        AudioQualityAnalyzer.Analyze(omitAudio.Audio, null), Guid.NewGuid(), Guid.NewGuid(), "I have books"),
                    CancellationToken.None);
                Equal(PronunciationAssessmentStatus.Completed, realOmit.Status, "Real ONNX omitted read status");
                Equal(PronunciationWordStatus.Omitted, realOmit.ScoreSummary.Words[2].Status,
                    "Expected real ONNX to mark missing 'three' as Omitted");
                True(realOmit.ScoreSummary.CompletenessScore <= 75.5,
                    $"Expected real ONNX omitted completeness <= 75%, got {realOmit.ScoreSummary.CompletenessScore:F1}");
                Console.WriteLine("PRONUNCIATION_REAL_ONNX status=PASS sources=system_tts_and_silence");
            }
            else
                Console.WriteLine("PRONUNCIATION_REAL_ONNX status=PARTIAL silence=PASS real_speech=SKIP reason=no_english_system_voice");
        }
        else
            Console.WriteLine("PRONUNCIATION_REAL_ONNX status=SKIP reason=model_not_installed");
    }

    private static AudioClip AttenuatePcm16Clip(AudioClip clip, double gain)
    {
        byte[] raw = clip.CopyWaveData();
        int dataOffset = 44;
        if (raw.Length >= 12 && raw[0] == 'R' && raw[1] == 'I')
        {
            int pos = 12;
            while (pos + 8 <= raw.Length)
            {
                int chunkSize = BitConverter.ToInt32(raw, pos + 4);
                if (raw[pos] == 'd' && raw[pos + 1] == 'a' && raw[pos + 2] == 't' && raw[pos + 3] == 'a')
                {
                    dataOffset = pos + 8;
                    break;
                }
                if (chunkSize < 0) break;
                pos += 8 + chunkSize + (chunkSize & 1);
            }
        }
        else
        {
            dataOffset = 0;
        }
        for (int i = dataOffset; i + 1 < raw.Length; i += 2)
        {
            short sample = BitConverter.ToInt16(raw, i);
            int scaled = (int)Math.Round(sample * gain);
            if (scaled > short.MaxValue) scaled = short.MaxValue;
            else if (scaled < short.MinValue) scaled = short.MinValue;
            raw[i] = (byte)(scaled & 0xFF);
            raw[i + 1] = (byte)((scaled >> 8) & 0xFF);
        }
        return new AudioClip(raw, clip.SampleRate, clip.Channels, clip.BitsPerSample, clip.Duration);
    }

    private static float[] BuildSyntheticCtcLogits(
        int vocabSize,
        int[] tokenSeq,
        int framesPerPhoneme,
        int gapFramesBetween,
        int overrideIndex,
        int overrideToken,
        HashSet<int> blankIndices = null,
        int extraPauseBeforeIndex = -1,
        int extraPauseFrames = 0)
    {
        var frameTokens = new List<int>();
        for (int g = 0; g < 2; g++) frameTokens.Add(0);
        for (int i = 0; i < tokenSeq.Length; i++)
        {
            if (i == extraPauseBeforeIndex)
            {
                for (int p = 0; p < extraPauseFrames; p++) frameTokens.Add(0);
            }
            int tok = tokenSeq[i];
            if (blankIndices != null && blankIndices.Contains(i)) tok = 0;
            else if (i == overrideIndex && overrideToken >= 0) tok = overrideToken;

            for (int f = 0; f < framesPerPhoneme; f++) frameTokens.Add(tok);
            for (int g = 0; g < gapFramesBetween; g++) frameTokens.Add(0);
        }

        var logits = new float[frameTokens.Count * vocabSize];
        for (int t = 0; t < frameTokens.Count; t++)
        {
            int active = frameTokens[t];
            int row = t * vocabSize;
            for (int v = 0; v < vocabSize; v++)
                logits[row + v] = (v == active) ? 8.0f : 0.0f;
        }
        return logits;
    }

    private sealed class StubPronunciationService : IPronunciationAssessmentService
    {
        private readonly PronunciationAssessmentResult _result;
        private readonly Exception _error;
        public int CallCount { get; private set; }
        public StubPronunciationService(PronunciationAssessmentResult result = null, Exception error = null)
        {
            _result = result;
            _error = error;
        }
        public Task<PronunciationAssessmentResult> AssessAsync(PronunciationAssessmentRequest request, CancellationToken cancellationToken)
        {
            CallCount++;
            if (_error != null) throw _error;
            return Task.FromResult(_result);
        }
        public void Dispose() { }
        public Task DisposeAsync() => Task.CompletedTask;
    }

    private static async Task RunPronunciationCalibrationAsync()
    {
        string localData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string modelDir = Path.Combine(localData, "ltpara", "Whiteboard", "Models", "ClassroomAi", "Pronunciation");
        if (!LocalPronunciationOptions.IsModelAvailable(modelDir))
        {
            Console.WriteLine("Pronunciation model not installed at: " + modelDir);
            return;
        }

        using var tts = new ClassroomAi.SystemSpeech.SystemSpeechSynthesisService();
        using var scorer = new LocalAcousticPronunciationService(new LocalPronunciationOptions(modelDir));

        var cases = new (string Label, string Reference, string Spoken, string AsrText)[]
        {
            ("STD-1", "I have three books.", "I have three books.", "I have three books"),
            ("STD-2", "She is good at English.", "She is good at English.", "She is good at English"),
            ("STD-3", "I like playing football after school.", "I like playing football after school.", "I like playing football after school"),
            ("MIS-1 (three->free, books->box)", "I have three books.", "I have free box.", "I have free box"),
            ("MIS-2 (completely wrong)", "She is good at English.", "He is bad at math.", "He is bad at math"),
            ("MIS-3 (same ASR, wrong audio)", "I have three books.", "I have free box.", "I have three books"),
            ("OMIT-1 (missing three)", "I have three books.", "I have books.", "I have books"),
        };

        Console.WriteLine("=== Local Wav2Vec2-GOP Real-Audio Calibration ===");
        foreach (var c in cases)
        {
            SpeechSynthesisResult synth = await tts.SynthesizeAsync(c.Spoken, CancellationToken.None);
            AudioQualityReport quality = AudioQualityAnalyzer.Analyze(synth.Audio, null);
            var req = new PronunciationAssessmentRequest(
                c.Reference, synth.Audio, quality, Guid.NewGuid(), Guid.NewGuid(), c.AsrText);
            PronunciationAssessmentResult res = await scorer.AssessAsync(req, CancellationToken.None);
            Console.WriteLine($"\n[{c.Label}] Status={res.Status} Elapsed={res.Elapsed.TotalMilliseconds:F0}ms");
            if (res.ScoreSummary != null)
            {
                PronunciationScoreSummary s = res.ScoreSummary;
                Console.WriteLine($"  Overall={s.OverallScore:F1} Acc={s.AccuracyScore:F1} Comp={s.CompletenessScore:F1} Flu={s.FluencyScore:F1} Stars={s.RewardStars} Title={s.GradeTitle}");
                foreach (WordPronunciationScore w in s.Words)
                {
                    var phStr = new StringBuilder();
                    foreach (PhonemePronunciationScore p in w.Phonemes)
                        phStr.Append($"{p.Phoneme}({p.Score:F0}) ");
                    Console.WriteLine($"    Word '{w.Word}': {w.AccuracyScore:F1} [{w.Status}] | {phStr}");
                }
            }
            else
            {
                Console.WriteLine("  Message: " + res.StatusMessage);
            }
        }

        // Silence check
        AudioClip silence = CreatePcm16Clip(16000, 2, _ => 0);
        AudioQualityReport silQ = AudioQualityAnalyzer.Analyze(silence, null);
        PronunciationAssessmentResult silRes = await scorer.AssessAsync(
            new PronunciationAssessmentRequest("I have three books.", silence, silQ, Guid.NewGuid(), Guid.NewGuid(), ""),
            CancellationToken.None);
        Console.WriteLine($"\n[SILENCE] Status={silRes.Status} Msg={silRes.StatusMessage}");
    }

    private sealed class SynchronousProgress<T> : IProgress<T>
    {
        private readonly Action<T> _callback;
        public SynchronousProgress(Action<T> callback) => _callback = callback;
        public void Report(T value) => _callback(value);
    }

    private sealed class StubGrammarService : IGrammarFeedbackService
    {
        private readonly Exception _error;
        public int CallCount { get; private set; }
        public StubGrammarService(Exception error) => _error = error;
        public Task<GrammarFeedbackResult> ReviewAsync(GrammarFeedbackRequest request, CancellationToken cancellationToken)
        {
            CallCount++;
            if (_error != null) throw _error;
            return Task.FromResult(new GrammarFeedbackResult(request, Array.Empty<GrammarCorrection>(), request.OriginalText, TimeSpan.Zero));
        }
    }

    private sealed class StubConversationService : ILocalConversationService
    {
        private readonly string _replyText;
        private readonly Exception _error;
        public int CallCount { get; private set; }
        public StubConversationService(string replyText = null, Exception error = null)
        {
            _replyText = replyText;
            _error = error;
        }
        public Task<TutorReply> ReplyAsync(TutorRequest request, CancellationToken cancellationToken) =>
            ReplyAsync(request, null, cancellationToken);
        public Task<TutorReply> ReplyAsync(TutorRequest request, IProgress<string> partialText, CancellationToken cancellationToken)
        {
            CallCount++;
            if (_error != null) throw _error;
            partialText?.Report(_replyText);
            return Task.FromResult(new TutorReply(request, _replyText, TimeSpan.FromMilliseconds(5)));
        }
        public void Dispose() { }
        public Task DisposeAsync() => Task.CompletedTask;
    }
}
