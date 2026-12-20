using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using ClassroomAi.Core.Feedback;

namespace ClassroomAi.Tests;

internal static partial class Program
{
    private sealed record GrammarAccuracyCase(string Category, string Source, string Expected, bool Strict = false);

    private static IEnumerable<GrammarAccuracyCase> GrammarAccuracyCorpus()
    {
        foreach (var sample in new[] {
            ("Can you tell me where is the library?", "Can you tell me where the library is?"),
            ("Do you know where are the books?", "Do you know where the books are?"),
            ("I wonder how is she.", "I wonder how she is."),
            ("Tell me where was he.", "Tell me where he was.") })
            yield return new("间接问句", sample.Item1, sample.Item2, true);
        var nouns = new[] { ("apple", "apples"), ("banana", "bananas"), ("book", "books"),
            ("box", "boxes"), ("class", "classes"), ("baby", "babies"), ("child", "children"),
            ("man", "men"), ("woman", "women"), ("person", "people"), ("foot", "feet"),
            ("tooth", "teeth"), ("mouse", "mice"), ("leaf", "leaves"), ("city", "cities"),
            ("country", "countries"), ("bus", "buses"), ("dress", "dresses"), ("story", "stories"),
            ("hobby", "hobbies"), ("tomato", "tomatoes"), ("potato", "potatoes"),
            ("sandwich", "sandwiches"), ("teacher", "teachers"), ("pencil", "pencils"),
            ("watch", "watches"), ("friend", "friends"), ("question", "questions"),
            ("notebook", "notebooks"), ("workbook", "workbooks"), ("textbook", "textbooks") };
        foreach (var noun in nouns)
        {
            yield return new("单复数", "I have two " + noun.Item1 + ".", "I have two " + noun.Item2 + ".", true);
            yield return new("数量疑问", "How many " + noun.Item1 + " do you have?", "How many " + noun.Item2 + " do you have?");
        }
        foreach (var verb in new[] { ("go", "goes", "to school"), ("have", "has", "a lesson"), ("like", "likes", "music"),
            ("love", "loves", "music"), ("play", "plays", "tennis"), ("study", "studies", "English"), ("watch", "watches", "TV"),
            ("read", "reads", "books"), ("write", "writes", "stories"), ("speak", "speaks", "English"), ("run", "runs", "in the park"),
            ("swim", "swims", "in the pool"), ("teach", "teaches", "English"), ("wash", "washes", "the cups"), ("enjoy", "enjoys", "music") })
        {
            yield return new("第三人称", "She " + verb.Item1 + " " + verb.Item3 + " every day.", "She " + verb.Item2 + " " + verb.Item3 + " every day.");
            yield return new("复数主谓", "They " + verb.Item2 + " " + verb.Item3 + " every day.", "They " + verb.Item1 + " " + verb.Item3 + " every day.", true);
            yield return new("does 后原形", "Does she " + verb.Item2 + " " + verb.Item3 + " every day?", "Does she " + verb.Item1 + " " + verb.Item3 + " every day?", true);
        }
        foreach (var verb in new[] { ("went", "go", "home"), ("ate", "eat", "lunch"), ("saw", "see", "her"), ("bought", "buy", "a book"),
            ("took", "take", "the bus"), ("made", "make", "a cake"), ("wrote", "write", "a letter"), ("drank", "drink", "water"),
            ("swam", "swim", "here"), ("played", "play", "tennis"), ("had", "have", "a class") })
        {
            yield return new("did 后原形", "Did you " + verb.Item1 + " " + verb.Item3 + " yesterday?", "Did you " + verb.Item2 + " " + verb.Item3 + " yesterday?", true);
            yield return new("情态动词", "You should " + verb.Item1 + " " + verb.Item3 + ".", "You should " + verb.Item2 + " " + verb.Item3 + ".", true);
        }
        foreach (var sample in new[] {
            ("be 一致", "He are happy.", "He is happy."),
            ("be 一致", "I is ready.", "I am ready."),
            ("be 一致", "We is late.", "We are late."),
            ("be 一致", "They was tired.", "They were tired."),
            ("主谓一致", "I has a dog.", "I have a dog."),
            ("否定一致", "She don't likes apples.", "She doesn't like apples."),
            ("否定一致", "They doesn't wants milk.", "They don't want milk."),
            ("否定一致", "He do not plays tennis.", "He does not play tennis."),
            ("否定一致", "We does not studies here.", "We do not study here."),
            ("否定原形", "I didn't ate lunch.", "I didn't eat lunch."),
            ("否定原形", "He doesn't goes home.", "He doesn't go home."),
            ("冠词", "I have a apple.", "I have an apple."),
            ("冠词", "I have an book.", "I have a book."),
            ("冠词", "It is an useful tool.", "It is a useful tool."),
            ("冠词", "She studies at an university.", "She studies at a university."),
            ("冠词", "Wait for a hour.", "Wait for an hour."),
            ("冠词", "He is a honest boy.", "He is an honest boy."),
            ("冠词", "I wear an uniform.", "I wear a uniform."),
            ("be 实义动词", "I am agree with you.", "I agree with you."),
            ("be 实义动词", "He is know my name.", "He knows my name."),
            ("be 实义动词", "I was agree with her.", "I agreed with her."),
            ("动名词", "I enjoy to read books.", "I enjoy reading books."),
            ("动名词", "She finished to write her homework.", "She finished writing her homework."),
            ("动名词", "We avoid to swim here.", "We avoid swimming here."),
            ("动名词", "He practices to speak English.", "He practices speaking English."),
            ("不定式", "I want go home.", "I want to go home."),
            ("不定式", "She needs buy a book.", "She needs to buy a book."),
            ("比较级", "This box is more bigger.", "This box is bigger."),
            ("比较级", "Her score is gooder today.", "Her score is better today."),
            ("不规则名词", "The childs are here.", "The children are here."),
            ("不可数名词", "This informations is useful.", "This information is useful."),
            ("不可数名词", "I need some advices.", "I need some advice."),
            ("存在句", "There is two books here.", "There are two books here."),
            ("存在句", "There are a cat here.", "There is a cat here."),
            ("语序", "Where you are going?", "Where are you going?"),
            ("年龄", "He has ten years old.", "He is ten years old."),
            ("代词", "Me like apples.", "I like apples."),
            ("代词", "Come with he.", "Come with him."),
            ("介词", "She is good in English.", "She is good at English."),
            ("介词", "I am interested on music.", "I am interested in music."),
            ("介词", "We went by foot.", "We went on foot."),
            ("介词", "I listen music.", "I listen to music."),
            ("介词", "She waits the bus.", "She waits for the bus."),
            ("地点副词", "I go to home.", "I go home."),
            ("地点副词", "We came to here.", "We came here."),
            ("介词", "We went to Beijing in train.", "We went to Beijing by train."),
            ("时间介词", "We meet in Monday.", "We meet on Monday."),
            ("时间介词", "The class starts on 8 o'clock.", "The class starts at 8 o'clock."),
            ("连词", "Although it rained, but we went out.", "Although it rained, we went out."),
            ("连词", "Because it rained, so I stayed home.", "Because it rained, I stayed home."),
            ("否定 be", "I am not agree with you.", "I do not agree with you."),
            ("否定 be", "He is not know the answer.", "He does not know the answer."),
            ("被动语态", "The book was write by her.", "The book was written by her."),
            ("完成时", "I have went home.", "I have gone home."),
            ("完成时", "She has ate lunch.", "She has eaten lunch."),
            ("完成时", "They have saw the film.", "They have seen the film.") })
            yield return new(sample.Item1, sample.Item2, sample.Item3, sample.Item1 != "时间介词");
        foreach (var sample in new[] {
            ("助动词原形", "Do they likes apples?", "Do they like apples?"),
            ("存在句", "There are an old book on the desk.", "There is an old book on the desk."),
            ("不定式", "We want play games.", "We want to play games."),
            ("不定式", "I want play music.", "I want to play music."),
            ("建议从句", "We recommend that she calls her doctor immediately.", "We recommend that she call her doctor immediately."),
            ("建议从句", "I suggest that he goes home at once.", "I suggest that he go home at once."),
            ("不定式", "They need read books.", "They need to read books."),
            ("不定式", "I need study English.", "I need to study English."),
            ("不定式", "She wants dance with us.", "She wants to dance with us."),
            ("助动词原形", "Did he plays football?", "Did he play football?"),
            ("助动词原形", "Does she went home?", "Does she go home?"),
            ("助动词原形", "She does not went home.", "She does not go home."),
            ("弯引号", "She don’t likes apples.", "She doesn’t like apples."),
            ("弯引号", "I didn’t ate lunch.", "I didn’t eat lunch."),
            ("弯引号", "He doesn’t goes home.", "He doesn’t go home."),
            ("完成时", "I have not went home.", "I have not gone home."),
            ("被动语态", "The picture was drew by her.", "The picture was drawn by her."),
            ("大小写", "SHE DON'T LIKE APPLES.", "SHE DOESN'T LIKE APPLES."),
            ("搭配", "My speaking English is bad.", "My spoken English is bad."),
            ("搭配", "I want to improve my speaking English this year.", "I want to improve my spoken English this year."),
            ("搭配", "Her writing English is very good.", "Her written English is very good."),
            ("规范表达", "I dunno what to do.", "I don't know what to do."),
            ("存在句", "There have many students in the library.", "There are many students in the library."),
            ("非谓语动词", "He is used to get up early every morning.", "He is used to getting up early every morning."),
            ("不可数名词", "She has made a great progress in math.", "She has made great progress in math."),
            ("搭配", "Please open the light before you read.", "Please turn on the light before you read."),
            ("主谓一致", "One of my friends are a doctor.", "One of my friends is a doctor."),
            ("虚拟语气", "If I am a bird, I would fly across the sea.", "If I were a bird, I would fly across the sea."),
            ("非谓语动词", "Seeing from the top of the hill, the city looks beautiful.", "Seen from the top of the hill, the city looks beautiful."),
            ("现在完成时", "I live in this city since 2018.", "I have lived in this city since 2018."),
            ("倒装句", "Not only she speaks English, but she also speaks French.", "Not only does she speak English, but she also speaks French."),
            ("强调句", "It was in the library where I met him yesterday.", "It was in the library that I met him yesterday."),
            ("过去完成时", "By the time we arrived, the train already left.", "By the time we arrived, the train had already left.") })
            yield return new(sample.Item1, sample.Item2, sample.Item3, true);
        yield return new("时间介词", "We meet on July.", "We meet in July.", true);
        yield return new("单复数", "I bought three notebook yesterday.", "I bought three notebooks yesterday.", true);
        yield return new("单复数", "She purchased four workbook last week.", "She purchased four workbooks last week.", true);
        yield return new("时间介词", "They arrived on April.", "They arrived in April.", true);
        yield return new("过去时", "She goes home yesterday.", "She went home yesterday.");
        yield return new("地点定语从句", "That is the college which she studied last year.", "That is the college where she studied last year.");
        yield return new("原因介词", "They left early because the thick fog.", "They left early because of the thick fog.");
        foreach (var sample in new[] {
            ("过去时", "Yesterday, I go to school.", "Yesterday, I went to school."),
            ("过去时", "She eat an apple last week.", "She ate an apple last week."),
            ("缺少 be", "I very happy today.", "I am very happy today."),
            ("进行时", "I am go home.", "I am going home."),
            ("时间介词", "I read at the morning.", "I read in the morning."),
            ("多处错误", "She don't likes an book.", "She doesn't like a book."),
            ("多处错误", "I have two childs and three box.", "I have two children and three boxes.") })
            yield return new(sample.Item1, sample.Item2, sample.Item3);
    }

    private static readonly string[] GrammarCorrectSentenceGuards = {
        "I appreciate his speaking English.", "I resent her speaking English.", "Do you mind my speaking English?",
        "I enjoy his writing English.", "I object to his speaking English.", "I remember her speaking English.",
        "I know who is the teacher.", "I wonder what is the matter.",
        "Hello, nice to meet you.", "Glad to meet you!", "Sounds great!", "Thank you very much!",
        "I'm fine, thank you.", "Can you tell me where the library is?", "Do you know what she likes?",
        "I wonder where he is.", "Where are you going?", "Does she like apples?", "Did you go yesterday?",
        "He doesn't like milk.", "I don't agree with you.", "She cannot swim.", "I won't go.",
        "I have two book reviews.", "We saw three boy scouts.", "There are two bus stops.",
        "I bought two apple pies.", "We visited three banana farms.", "How many school buses are there?",
        "How many apple orchards are there?", "We met both day and night.", "There is some water.",
        "There is a lot of progress.", "There is some glass on the table.", "There is some mathematics in the course.",
        "There is some news.", "There are a lot of people.", "There are a few apples.",
        "There are a hundred children in our school.", "There are a thousand people here.",
        "There are a couple of books here.", "There are a dozen eggs in the box.",
        "There are a large number of students.", "There are a million reasons to stay.",
        "This is the university which I studied at.", "The school which we studied was unusual.",
        "This is the school which I visited last year.", "We stayed home because the rain was heavy.",
        "The match was canceled because of the rain.", "They left because the weather changed.",
        "I need study time.", "I need dance lessons.", "We want swim goggles.",
        "She needs study materials.", "They wanted dance music.", "He needed a break.",
        "The news is good.", "Physics is interesting.", "Mathematics is useful.", "I have a book.",
        "He is an honest boy.", "She is an NBA player.", "I bought an MP3 player.", "He is a university student.",
        "I wear a uniform.", "It is a useful tool.", "I have an umbrella.", "She has a one-year-old dog.",
        "He is an hour late.", "The book is read by students.", "The shop is open.", "The door was closed.",
        "The company is run by her.", "I have read the book.", "She has gone home.", "They have seen the film.",
        "I have lived here since last year.", "I am talking about last weekend.", "I see that she went yesterday.",
        "I have a friend who arrived yesterday.", "I like the picture she drew last week.",
        "I saw you very happy at the party.", "It makes you very happy.", "I find it very good.",
        "I wish you very good luck.", "I feel it very important.", "My speaking English helps her learn.",
        "Her writing English poems makes me happy.", "We can practice speaking English in our lessons.",
        "I enjoy reading books.", "I like to read books.", "I want to go home.", "We need help.",
        "I need sleep.", "She is good in English class.", "We met in train stations.", "He sat in the train.",
        "I go home.", "We arrive in Beijing.", "I listen to music.", "Wait for me.", "We walked on foot.",
        "We play basketball.", "I like to play piano music.", "She plays the piano.", "My birthday is on May 5th.",
        "We met on the morning of June 1st.", "We are on summer vacation.", "The course starts in July.",
        "We meet on Mondays.", "The class starts at 8 o'clock.", "Although it rained, we went out.",
        "Because it rained, I stayed home.", "If I were you, I would go.", "I wish he were here.",
        "I will see you tomorrow.", "Can he have a book?", "We should have lunch.", "The cat is not on the table.",
        "Emma visited Beijing yesterday.", "I would like some advice.", "The information is useful.",
        "He studies English every day.", "They study English every day.", "I am happy.", "We are ready.",
        "They were tired.", "I eat apples; she eats bananas.", "She likes apples. He likes books.",
        "I have two books.\nThey have three pens.",
        "Tom and I are classmates.", "You and I are good friends.", "He and she are friends.",
        "One of you is the winner.", "One of you has my pen.", "The person who helped you is here.",
        "The students behind it are laughing.", "The dogs near it play in the park.", "Everyone but you is here.",
        "What we do works well.", "Nothing we do works.", "What you do made me happy.",
        "What she does works well.", "What you did made me happy.", "Everything she did helped us.",
        // K12 High School & Middle School comprehensive correct-sentence guards (zero false positives)
        "If I were you, I would take the advice.",
        "I wish I had studied harder last term.",
        "I suggest that he go to the library right away.",
        "The evidence suggests that he lives here.", "I suggest that he should go at once.",
        "The results suggest that she needs help immediately.", "We recommend that she leave immediately.",
        "We meet on July 4th.", "They met on May Day.", "We meet on June the first.",
        "We meet on July 10.", "We leave on March 3rd.", "They have two notebook covers.",
        "I bought three workbook sets yesterday.", "I have three notebooks.",
        "We left on summer vacation.", "My birthday is on October 10.",
        "The teacher insisted that she finish the report on time.",
        "It is high time we started preparing for the exam.",
        "Never have I seen such a breathtaking view.",
        "Not only does she speak English well, but she also writes clearly.",
        "Only in this way can we solve the environmental problem.",
        "Hardly had we arrived when it began to rain.",
        "Seldom does he make the same mistake twice.",
        "It was Tom who broke the classroom window yesterday.",
        "It is in the library that we study every afternoon.",
        "What an exciting basketball match it was!",
        "How fluently she speaks English!",
        "My sister, who lives in Shanghai, works as a doctor.",
        "The school where I studied three years ago has a new library.",
        "The reason why he was late is that he missed the bus.",
        "That he passed the exam surprised everyone in the class.",
        "Whether we will go hiking depends on the weather.",
        "Whoever breaks the rule will be punished.",
        "Seen from the top of the hill, the city looks magnificent.",
        "Walking along the street, I met an old classmate.",
        "I look forward to hearing from you soon.",
        "He is used to getting up early every morning.",
        "She used to live in a small village near the river.",
        "Having finished his homework, he went out to play.",
        "It is important for students to develop good reading habits.",
        "The teacher made us repeat the sentence three times.",
        "If it rains tomorrow, we will stay at home.",
        "By the time we got to the station, the train had already left.",
        "She has kept this library book for two weeks.",
        "The homework must be handed in before Friday.",
        "Great changes have taken place in our hometown since 2015.",
        "One of my best friends is studying in London.",
        "Neither Tom nor his brothers are interested in video games.",
        "Either you or he is responsible for cleaning the blackboard.",
        "The teacher, together with her students, is visiting the museum.",
        "The number of students in our club is increasing.",
        "A number of students are reading in the library.",
        "Two thirds of the water is clean.",
        "Not only the students but also the teacher enjoys the music.",
        "Everything in the classroom looks tidy and bright.",
        "Something strange happened on my way home.",
        "This dictionary is mine, not yours.",
        "Please help yourself to some fruit.",
        "He runs much faster than his brother.",
        "The more you practice, the better your English will become.",
        "She is one of the tallest girls in our school.",
        "It takes me twenty minutes to walk to school.",
        "She spent two hours finishing her science project.",
        "He doesn't like coffee, does he?",
        "Let's go to the park, shall we?",
        "Would you like something warm to drink?",
        "There is a pen and two notebooks on the desk.",
        "There will be a sports meeting next Monday.",
        "Please turn off the lights when you leave the room.",
        "A knife is used to cut bread.",
        "They are used to make paper.",
        "They were used to carry water.",
        "It was the library where I met him.",
        "There have been many changes in our city.",
        "I live here since it is cheap.",
        "The teacher insisted that she study harder.",
        "We saw a weather forecast today.",
        "If I am late, I will call you.",
        "", "   "
    };

    private static void RunGrammarAccuracyTests(string reportPath = null)
    {
        var failures = new List<string>();
        var rows = new List<string> { "Category,Mode,Kind,Source,Expected,Actual,CorrectionCount,Result" };
        var corpus = GrammarAccuracyCorpus().ToArray();
        int checks = 0;
        foreach (GrammarRuleMode mode in new[] { GrammarRuleMode.Full, GrammarRuleMode.StrictHighPrecision })
        {
            var service = new RuleBasedGrammarFeedbackService(mode);
            foreach (var sample in corpus)
            {
                bool required = mode == GrammarRuleMode.Full || sample.Strict;
                CheckSentence(sample.Category, "error", sample.Source, sample.Expected, required);
                CheckSentence(sample.Category, "corrected", sample.Expected, sample.Expected, true);
            }
            foreach (string sentence in GrammarCorrectSentenceGuards)
                CheckSentence("正确句保护", "correct", sentence, sentence, true);

            void CheckSentence(string category, string kind, string source, string expected, bool required)
            {
                var request = new GrammarFeedbackRequest(source, "GrammarAccuracyCorpus");
                GrammarFeedbackResult result = service.ReviewAsync(request, CancellationToken.None).GetAwaiter().GetResult();
                bool valid = result.OriginalText == source && result.SessionId == request.SessionId && result.TurnId == request.TurnId;
                int end = 0;
                foreach (GrammarCorrection correction in result.Corrections.OrderBy(c => c.StartIndex))
                {
                    valid &= correction.StartIndex >= end && correction.Length > 0 &&
                        correction.StartIndex + correction.Length <= source.Length &&
                        source.Substring(correction.StartIndex, correction.Length) == correction.OriginalFragment &&
                        correction.SuggestedFragment != correction.OriginalFragment;
                    end = correction.StartIndex + correction.Length;
                }
                valid &= GrammarCorrectionValidator.Apply(source, result.Corrections) == result.CorrectedText;
                if (required)
                {
                    checks++;
                    valid &= result.CorrectedText == expected && (kind == "error" ? result.Corrections.Count > 0 : result.Corrections.Count == 0);
                }
                if (!valid)
                    failures.Add(mode + " " + category + " " + kind + " '" + source + "' -> '" + result.CorrectedText + "' expected '" + expected + "'");
                rows.Add(string.Join(",", new[] { category, mode.ToString(), kind, source, expected, result.CorrectedText,
                    result.Corrections.Count.ToString(), valid ? (required ? "PASS" : "OBSERVED") : "FAIL" }.Select(CsvCell)));
            }
        }
        if (!string.IsNullOrWhiteSpace(reportPath))
        {
            string path = Path.GetFullPath(reportPath);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllLines(path, rows, new UTF8Encoding(true));
        }
        Console.WriteLine("GRAMMAR_CORPUS errors=" + corpus.Length + " correct_guards=" + GrammarCorrectSentenceGuards.Length +
            " strict_error_checks=" + corpus.Count(c => c.Strict) + " required_checks=" + checks + " failures=" + failures.Count);
        foreach (string failure in failures) Console.WriteLine("GRAMMAR_FAIL " + failure);
        if (failures.Count > 0) throw new InvalidOperationException("Grammar corpus failed " + failures.Count + " checks.");
        RunGrammarMeaningProtectionTests();
        static string CsvCell(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    private static void RunGrammarMeaningProtectionTests()
    {
        var blockedSamples = new[] {
            ("I don't like apples.", "I like apples."),
            ("I dunno what to do.", "I know what to do."),
            ("I dont like apples.", "I like apples."),
            ("I have two book reviews.", "I have two books reviews."),
            ("There are a hundred children in our school.", "There is a hundred children in our school."),
            ("I need study time.", "I need to study time."),
            ("I need dance lessons.", "I need to dance lessons."),
            ("We meet on July 10.", "We are meeting on July 10."),
            ("They leave on May 1st.", "They will leave on May 1st."),
            ("I arrive on March 2.", "I am arriving on March 2."),
            ("I bought two notebook covers.", "I bought two notebooks covers."),
            ("How many apple orchards are there?", "How many apples orchards are there?"),
            ("I appreciate his speaking English.", "I appreciate his spoken English."),
            ("My speaking English helps her learn.", "My spoken English helps her learn."),
            ("She cannot swim.", "She can swim."), ("I will go.", "I will not go."),
            ("I have three books.", "I have two books."), ("He is 10 years old.", "He is 11 years old.")
        };
        foreach (var sample in blockedSamples)
            True(GrammarCorrectionValidator.LocateAndNormalize(sample.Item1, 0, sample.Item1.Length,
                sample.Item1, sample.Item2, "语法", "Model suggestion") == null,
                "Model correction must preserve meaning '" + sample.Item1 + "' -> '" + sample.Item2 + "'");
        var allowedSamples = new[] {
            ("I am not agree with you.", "I do not agree with you."),
            ("I don't have no money.", "I don't have any money."),
            ("I have three book.", "I have three books."),
            ("She needs buy a book.", "She needs to buy a book."),
            ("We meet on July.", "We meet in July."),
            ("She meet on July 10.", "She meets on July 10."),
            ("There are a pencil here.", "There is a pencil here."),
            ("I dunno what to do.", "I don't know what to do."),
            ("I dont like apples.", "I don't like apples."),
            ("I want to improve my speaking English this year.", "I want to improve my spoken English this year."),
            ("My speaking English is bad.", "My spoken English is bad.")
        };
        foreach (var sample in allowedSamples)
            True(GrammarCorrectionValidator.LocateAndNormalize(sample.Item1, 0, sample.Item1.Length,
                sample.Item1, sample.Item2, "语法", "Model suggestion") != null,
                "Real grammar correction must remain available '" + sample.Item1 + "' -> '" + sample.Item2 + "'");
        Console.WriteLine("GRAMMAR_MEANING checks=" + (blockedSamples.Length + allowedSamples.Length) + " failures=0");
    }
}
