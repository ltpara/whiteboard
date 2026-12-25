using ClassroomAi.Core.Feedback;
using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace ClassroomAi.Wpf
{
    public enum CompanionDockMode
    {
        FloatingCenter = 0,
        DockedRight = 1,
        MinimizedToOrb = 2
    }

    public sealed class CoursewareContextResult
    {
        public string ContextText { get; }
        public bool IsOnlineFullDeck { get; }
        public int TotalPageCount { get; }
        public int ActivePageNumber { get; }
        public IReadOnlyList<int> IncludedPageNumbers { get; }
        public bool IncludedOutline { get; }

        public CoursewareContextResult(
            string contextText,
            bool isOnlineFullDeck,
            int totalPageCount,
            int activePageNumber,
            IReadOnlyList<int> includedPageNumbers,
            bool includedOutline)
        {
            ContextText = contextText ?? string.Empty;
            IsOnlineFullDeck = isOnlineFullDeck;
            TotalPageCount = totalPageCount;
            ActivePageNumber = activePageNumber;
            IncludedPageNumbers = includedPageNumbers ?? Array.Empty<int>();
            IncludedOutline = includedOutline;
        }
    }

    [DataContract]
    public sealed class WordFlashcardData
    {
        [DataMember(Order = 0)] public string Word { get; set; } = string.Empty;
        [DataMember(Order = 1)] public string Phonetic { get; set; } = string.Empty;
        [DataMember(Order = 2)] public string Translation { get; set; } = string.Empty;
        [DataMember(Order = 3)] public string Definition { get; set; } = string.Empty;
        [DataMember(Order = 4)] public string ExampleSentence { get; set; } = string.Empty;
        [DataMember(Order = 5)] public bool ShowingBack { get; set; }

        public WordFlashcardData Clone()
        {
            return new WordFlashcardData
            {
                Word = Word ?? string.Empty,
                Phonetic = Phonetic ?? string.Empty,
                Translation = Translation ?? string.Empty,
                Definition = Definition ?? string.Empty,
                ExampleSentence = ExampleSentence ?? string.Empty,
                ShowingBack = ShowingBack
            };
        }
    }

    public sealed class TutorDictionaryEntry
    {
        public string Word { get; set; } = string.Empty;
        public string Phonetic { get; set; } = string.Empty;
        public string Translation { get; set; } = string.Empty;
        public string Definition { get; set; } = string.Empty;
    }

    /// <summary>
    /// Optional host-provided English dictionary hook for offline spelling suggestions and word spotlight lookup.
    /// </summary>
    public interface ITutorDictionaryProvider
    {
        TutorDictionaryEntry LookupWord(string word);
        void AppendOfflineSpellingCorrections(string sourceText, List<GrammarCorrection> targetCorrections);
    }

    /// <summary>Optional sentence context for ambiguous inflected words.</summary>
    public interface IContextualTutorDictionaryProvider : ITutorDictionaryProvider
    {
        TutorDictionaryEntry LookupWord(string word, string sourceText, int wordStartIndex = -1);
    }
}
