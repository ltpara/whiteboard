using ClassroomAi.Core.Conversation;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Whiteboard.App
{
    internal sealed class SampleLessonDescriptor
    {
        public string DisplayTitle { get; }
        public string FileName { get; }
        public string FilePath { get; }
        public TutorDifficultyLevel RecommendedDifficulty { get; }

        public SampleLessonDescriptor(string displayTitle, string fileName, string filePath,
            TutorDifficultyLevel recommendedDifficulty)
        {
            DisplayTitle = displayTitle;
            FileName = fileName;
            FilePath = filePath;
            RecommendedDifficulty = recommendedDifficulty;
        }
    }

    /// <summary>
    /// Provides 3 ready-to-demo K12 English Word (.docx) lesson plans (grades 1-3, 4-6, 7-9).
    /// Automatically reads from the bundled SampleLessons directory and self-generates them on demand
    /// if missing, so teachers can launch a complete lesson demo in 1 click without searching folders.
    /// </summary>
    internal static class SampleLessonCatalog
    {
        private sealed class SeedDefinition
        {
            public string DisplayTitle { get; set; }
            public string FileName { get; set; }
            public TutorDifficultyLevel Difficulty { get; set; }
            public string DifficultyLabel { get; set; }
            public string ScenarioLabel { get; set; }
            public (string English, string Chinese)[] Sentences { get; set; }
        }

        private static readonly SeedDefinition[] BuiltInSeeds =
        {
            new SeedDefinition
            {
                DisplayTitle = "🌱 小学三年级 · 水果与颜色（启蒙）",
                FileName = "01_小学三年级_水果与颜色_启蒙.docx",
                Difficulty = TutorDifficultyLevel.Beginner,
                DifficultyLabel = "启蒙（1-3年级）",
                ScenarioLabel = "水果与颜色",
                Sentences = new[]
                {
                    ("Hello! Look at my fruit basket.", "你好！快看看我的水果篮。"),
                    ("I have three red apples.", "我有三个红苹果。"),
                    ("Do you like yellow bananas?", "你喜欢黄色的香蕉吗？"),
                    ("Yes, I do! They are sweet.", "是的，我喜欢！它们甜甜的。"),
                    ("My favorite fruit is orange.", "我最喜欢的水果是橙子。"),
                    ("Let's share the fruit together!", "让我们一起分享水果吧！")
                }
            },
            new SeedDefinition
            {
                DisplayTitle = "📘 小学五年级 · 校园与周末生活（进阶）",
                FileName = "02_小学五年级_校园与周末生活_进阶.docx",
                Difficulty = TutorDifficultyLevel.Intermediate,
                DifficultyLabel = "进阶（4-6年级）",
                ScenarioLabel = "校园与周末生活",
                Sentences = new[]
                {
                    ("Good morning, class! What classes do we have today?", "同学们早上好！我们今天有什么课？"),
                    ("My favorite subject is English because it is fun.", "我最喜欢的科目是英语，因为它很有趣。"),
                    ("I like reading storybooks in the school library.", "我喜欢在学校图书馆里读故事书。"),
                    ("What do you usually do on weekends?", "你周末通常做什么？"),
                    ("I often play football with my friends after school.", "我放学后经常和朋友们踢足球。"),
                    ("Last Sunday, I went to the park with my family.", "上周日我和家人去了公园。")
                }
            },
            new SeedDefinition
            {
                DisplayTitle = "🚀 初中九年级 · 环保与绿色生活（中考模拟）",
                FileName = "03_初中九年级_环保与绿色生活_中考.docx",
                Difficulty = TutorDifficultyLevel.Advanced,
                DifficultyLabel = "初中（7-9年级）",
                ScenarioLabel = "环保与绿色生活",
                Sentences = new[]
                {
                    ("Protecting the environment is everyone's responsibility.", "保护环境是每个人的责任。"),
                    ("We should recycle plastic bottles and save clean water every day.", "我们应该每天回收塑料瓶并节约洁净水资源。"),
                    ("Going to school by bike or on foot helps reduce air pollution.", "骑自行车或步行上学有助于减少空气污染。"),
                    ("Remember to turn off the lights when you leave the classroom.", "离开教室时记得随手关灯。"),
                    ("Small green habits in daily life can make a big difference.", "日常生活中的小小绿色习惯能带来大改变。"),
                    ("What will you do to make our earth cleaner and greener?", "你会做些什么让我们的地球更洁净、更绿意盎然呢？")
                }
            }
        };

        public static string GetSampleLessonsDirectory(string baseDirectory = null)
        {
            string root = string.IsNullOrWhiteSpace(baseDirectory)
                ? AppDomain.CurrentDomain.BaseDirectory
                : baseDirectory;
            return Path.Combine(root, "SampleLessons");
        }

        public static IReadOnlyList<SampleLessonDescriptor> EnsureAndListLessons(string baseDirectory = null)
        {
            string dir = GetSampleLessonsDirectory(baseDirectory);
            try { Directory.CreateDirectory(dir); }
            catch { }

            var result = new List<SampleLessonDescriptor>(BuiltInSeeds.Length);
            foreach (SeedDefinition seed in BuiltInSeeds)
            {
                string path = Path.Combine(dir, seed.FileName);
                if (!File.Exists(path))
                {
                    try
                    {
                        TutorTranscriptDocument doc = BuildLessonDocument(seed);
                        TutorTranscriptCodec.ExportToFile(doc, path);
                    }
                    catch (Exception ex)
                    {
                        ApplicationLog.Error($"Failed to materialize sample lesson '{seed.FileName}'.", ex);
                    }
                }
                result.Add(new SampleLessonDescriptor(seed.DisplayTitle, seed.FileName, path, seed.Difficulty));
            }
            return result;
        }

        internal static TutorTranscriptDocument BuildLessonDocument(SampleLessonDescriptor descriptor)
        {
            if (descriptor != null && File.Exists(descriptor.FilePath))
            {
                TutorTranscriptDocument loaded = TutorTranscriptCodec.ImportFromFile(descriptor.FilePath);
                loaded.ImportedAsLessonMaterial = true;
                return loaded;
            }
            SeedDefinition match = BuiltInSeeds.FirstOrDefault(s =>
                string.Equals(s.FileName, descriptor?.FileName, StringComparison.OrdinalIgnoreCase)) ?? BuiltInSeeds[0];
            return BuildLessonDocument(match);
        }

        private static TutorTranscriptDocument BuildLessonDocument(SeedDefinition seed)
        {
            var doc = new TutorTranscriptDocument
            {
                Title = seed.DisplayTitle,
                ScenarioLabel = seed.ScenarioLabel,
                Topic = seed.ScenarioLabel,
                TutorName = "Emma",
                DifficultyLabel = seed.DifficultyLabel,
                ImportedAsLessonMaterial = true,
                ExportedAt = DateTimeOffset.Now
            };
            foreach (var (en, zh) in seed.Sentences)
            {
                doc.Turns.Add(new TutorTranscriptTurn
                {
                    Role = ClassroomRole.Tutor.ToString(),
                    SpeakerLabel = "课文示范",
                    Text = en,
                    Translation = zh
                });
            }
            return doc;
        }
    }
}
