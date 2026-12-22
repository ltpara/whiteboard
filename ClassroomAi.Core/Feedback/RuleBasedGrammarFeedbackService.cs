using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ClassroomAi.Core.Feedback
{
    public enum GrammarRuleMode
    {
        /// <summary>
        /// Full offline rules for fallback and for candidates that the local model can verify.
        /// </summary>
        Full = 0,

        /// <summary>
        /// High-precision K12 rules for instant preview and merging with model feedback.
        /// </summary>
        StrictHighPrecision = 1
    }

    /// <summary>
    /// Fast offline K12 grammar checker focused on high-frequency student error types.
    /// Supports <see cref="GrammarRuleMode.Full"/> for pure-offline fallback and
    /// <see cref="GrammarRuleMode.StrictHighPrecision"/> for pairing with the model.
    /// </summary>
    public sealed class RuleBasedGrammarFeedbackService : IGrammarFeedbackService
    {
        private readonly GrammarRuleMode _mode;

        public RuleBasedGrammarFeedbackService(GrammarRuleMode mode = GrammarRuleMode.Full)
        {
            _mode = mode;
        }
        private static readonly Dictionary<string, string> CountableNounPlurals =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["apple"] = "apples", ["banana"] = "bananas", ["orange"] = "oranges", ["pear"] = "pears",
                ["egg"] = "eggs", ["cake"] = "cakes", ["cookie"] = "cookies", ["sandwich"] = "sandwiches",
                ["hamburger"] = "hamburgers", ["tomato"] = "tomatoes", ["potato"] = "potatoes",
                ["book"] = "books", ["pen"] = "pens", ["pencil"] = "pencils", ["eraser"] = "erasers",
                ["notebook"] = "notebooks", ["textbook"] = "textbooks", ["workbook"] = "workbooks",
                ["ruler"] = "rulers", ["bag"] = "bags", ["box"] = "boxes", ["desk"] = "desks",
                ["chair"] = "chairs", ["table"] = "tables", ["window"] = "windows", ["door"] = "doors",
                ["room"] = "rooms", ["house"] = "houses", ["school"] = "schools", ["class"] = "classes",
                ["student"] = "students", ["teacher"] = "teachers", ["friend"] = "friends",
                ["boy"] = "boys", ["girl"] = "girls", ["kid"] = "kids", ["child"] = "children",
                ["man"] = "men", ["woman"] = "women", ["person"] = "people", ["baby"] = "babies",
                ["cat"] = "cats", ["dog"] = "dogs", ["bird"] = "birds", ["panda"] = "pandas",
                ["animal"] = "animals", ["monkey"] = "monkeys", ["tiger"] = "tigers", ["lion"] = "lions",
                ["elephant"] = "elephants", ["rabbit"] = "rabbits", ["duck"] = "ducks", ["horse"] = "horses",
                ["bear"] = "bears", ["tree"] = "trees", ["flower"] = "flowers", ["leaf"] = "leaves",
                ["car"] = "cars", ["bus"] = "buses", ["bike"] = "bikes", ["train"] = "trains",
                ["plane"] = "planes", ["ship"] = "ships", ["day"] = "days", ["week"] = "weeks",
                ["month"] = "months", ["year"] = "years", ["hour"] = "hours", ["minute"] = "minutes",
                ["word"] = "words", ["sentence"] = "sentences", ["question"] = "questions",
                ["answer"] = "answers", ["story"] = "stories", ["game"] = "games", ["sport"] = "sports",
                ["song"] = "songs", ["movie"] = "movies", ["picture"] = "pictures", ["photo"] = "photos",
                ["cup"] = "cups", ["glass"] = "glasses", ["plate"] = "plates", ["bowl"] = "bowls",
                ["shoe"] = "shoes", ["sock"] = "socks", ["hand"] = "hands", ["foot"] = "feet",
                ["tooth"] = "teeth", ["eye"] = "eyes", ["ear"] = "ears", ["subject"] = "subjects",
                ["hobby"] = "hobbies", ["idea"] = "ideas", ["thing"] = "things", ["color"] = "colors",
                ["season"] = "seasons", ["country"] = "countries", ["city"] = "cities",
                ["park"] = "parks", ["zoo"] = "zoos", ["star"] = "stars", ["ball"] = "balls",
                ["toy"] = "toys", ["gift"] = "gifts", ["present"] = "presents", ["card"] = "cards",
                ["ticket"] = "tickets", ["phone"] = "phones", ["computer"] = "computers",
                ["problem"] = "problems", ["mistake"] = "mistakes", ["example"] = "examples",
                ["page"] = "pages", ["letter"] = "letters", ["number"] = "numbers", ["place"] = "places",
                ["hat"] = "hats", ["shirt"] = "shirts", ["dress"] = "dresses", ["mouse"] = "mice",
                ["watch"] = "watches"
            };

        private static readonly Dictionary<string, string> IrregularPluralTypos =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["childs"] = "children",
                ["foots"] = "feet",
                ["tooths"] = "teeth",
                ["mouses"] = "mice",
                ["mans"] = "men",
                ["womans"] = "women",
                ["sheeps"] = "sheep",
                ["homeworks"] = "homework",
                ["informations"] = "information",
                ["advices"] = "advice"
            };

        private static readonly Dictionary<string, string> PastTenseVerbs =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["go"] = "went", ["eat"] = "ate", ["see"] = "saw", ["buy"] = "bought",
                ["do"] = "did", ["have"] = "had", ["has"] = "had", ["come"] = "came",
                ["take"] = "took", ["make"] = "made", ["get"] = "got", ["give"] = "gave",
                ["find"] = "found", ["say"] = "said", ["tell"] = "told", ["run"] = "ran",
                ["swim"] = "swam", ["write"] = "wrote", ["drink"] = "drank", ["sleep"] = "slept",
                ["meet"] = "met", ["sing"] = "sang", ["draw"] = "drew", ["fly"] = "flew",
                ["play"] = "played", ["watch"] = "watched", ["visit"] = "visited", ["study"] = "studied",
                ["walk"] = "walked", ["talk"] = "talked", ["work"] = "worked", ["cook"] = "cooked",
                ["clean"] = "cleaned", ["help"] = "helped", ["finish"] = "finished", ["stay"] = "stayed",
                ["am"] = "was", ["is"] = "was", ["are"] = "were"
            };

        private static readonly Dictionary<string, string> PastToBaseVerbs =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["went"] = "go", ["ate"] = "eat", ["saw"] = "see", ["bought"] = "buy",
                ["had"] = "have", ["came"] = "come", ["took"] = "take", ["made"] = "make",
                ["got"] = "get", ["gave"] = "give", ["found"] = "find", ["said"] = "say",
                ["told"] = "tell", ["ran"] = "run", ["swam"] = "swim", ["wrote"] = "write",
                ["drank"] = "drink", ["slept"] = "sleep", ["met"] = "meet", ["played"] = "play",
                ["watched"] = "watch", ["visited"] = "visit", ["studied"] = "study", ["liked"] = "like",
                ["wanted"] = "want", ["worked"] = "work", ["brought"] = "bring", ["broke"] = "break",
                ["left"] = "leave", ["forgot"] = "forget"
            };

        private static readonly Dictionary<string, string> ThirdPersonSingularVerbs =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["go"] = "goes", ["do"] = "does", ["have"] = "has", ["like"] = "likes",
                ["love"] = "loves", ["want"] = "wants", ["need"] = "needs", ["play"] = "plays",
                ["eat"] = "eats", ["drink"] = "drinks", ["live"] = "lives", ["work"] = "works",
                ["study"] = "studies", ["watch"] = "watches", ["read"] = "reads", ["write"] = "writes",
                ["speak"] = "speaks", ["listen"] = "listens", ["look"] = "looks", ["come"] = "comes",
                ["run"] = "runs", ["swim"] = "swims", ["sing"] = "sings", ["walk"] = "walks",
                ["teach"] = "teaches", ["wash"] = "washes", ["enjoy"] = "enjoys"
            };

        private static readonly Dictionary<string, string> ThirdPersonToBaseVerbs = BuildThirdPersonToBaseVerbs();

        private static Dictionary<string, string> BuildThirdPersonToBaseVerbs()
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in ThirdPersonSingularVerbs) result[pair.Value] = pair.Key;
            return result;
        }

        private static readonly Dictionary<string, string> IncorrectPerfectParticiples =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["went"] = "gone", ["ate"] = "eaten", ["saw"] = "seen", ["wrote"] = "written",
                ["drank"] = "drunk", ["swam"] = "swum", ["took"] = "taken", ["gave"] = "given",
                ["ran"] = "run", ["sang"] = "sung", ["drew"] = "drawn", ["flew"] = "flown",
                ["knew"] = "known", ["began"] = "begun", ["broke"] = "broken", ["chose"] = "chosen",
                ["drove"] = "driven", ["fell"] = "fallen", ["grew"] = "grown", ["rode"] = "ridden",
                ["spoke"] = "spoken", ["stole"] = "stolen", ["threw"] = "thrown", ["wore"] = "worn"
            };

        private static readonly Dictionary<string, string> PassiveParticiples =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["write"] = "written", ["wrote"] = "written", ["eat"] = "eaten", ["ate"] = "eaten",
                ["give"] = "given", ["gave"] = "given", ["take"] = "taken", ["took"] = "taken",
                ["make"] = "made", ["see"] = "seen", ["saw"] = "seen", ["do"] = "done",
                ["speak"] = "spoken", ["spoke"] = "spoken", ["break"] = "broken", ["broke"] = "broken",
                ["choose"] = "chosen", ["chose"] = "chosen", ["drive"] = "driven", ["drove"] = "driven",
                ["draw"] = "drawn", ["drew"] = "drawn", ["wear"] = "worn", ["wore"] = "worn",
                ["build"] = "built", ["teach"] = "taught", ["buy"] = "bought", ["sell"] = "sold", ["send"] = "sent"
            };

        private static readonly Dictionary<string, string> ProgressiveIngVerbs =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["play"] = "playing", ["go"] = "going", ["eat"] = "eating", ["read"] = "reading",
                ["write"] = "writing", ["run"] = "running", ["swim"] = "swimming", ["study"] = "studying",
                ["watch"] = "watching", ["listen"] = "listening", ["do"] = "doing", ["cook"] = "cooking",
                ["walk"] = "walking", ["talk"] = "talking", ["sleep"] = "sleeping", ["sing"] = "singing",
                ["draw"] = "drawing", ["dance"] = "dancing",
                ["happen"] = "happening", ["rain"] = "raining", ["snow"] = "snowing",
                ["cry"] = "crying", ["laugh"] = "laughing", ["smile"] = "smiling",
                ["sit"] = "sitting", ["stand"] = "standing", ["learn"] = "learning", ["teach"] = "teaching",
                ["speak"] = "speaking", ["tell"] = "telling", ["say"] = "saying",
                ["give"] = "giving", ["take"] = "taking", ["make"] = "making", ["get"] = "getting",
                ["buy"] = "buying", ["sell"] = "selling", ["bring"] = "bringing", ["send"] = "sending",
                ["leave"] = "leaving", ["begin"] = "beginning", ["grow"] = "growing",
                ["wear"] = "wearing", ["carry"] = "carrying", ["arrive"] = "arriving",
                ["wait"] = "waiting", ["try"] = "trying", ["come"] = "coming",
                ["work"] = "working", ["live"] = "living", ["fly"] = "flying",
                ["jump"] = "jumping", ["climb"] = "climbing", ["drive"] = "driving",
                ["travel"] = "traveling", ["visit"] = "visiting", ["shine"] = "shining",
                ["blow"] = "blowing", ["move"] = "moving"
            };

        private static readonly Dictionary<string, string> IngToBaseVerbs = BuildIngToBaseVerbs();

        private static Dictionary<string, string> BuildIngToBaseVerbs()
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in ProgressiveIngVerbs) result[pair.Value] = pair.Key;
            return result;
        }

        // Subset of ProgressiveIngVerbs that can NEVER validly appear in base form directly after ANY "be" verb
        // (excludes words that are also valid adjectives, passive past participles like "read/come/run", or standalone nouns like "work/play")
        private static readonly HashSet<string> AnyBeUnambiguousBaseVerbs =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "happen", "go", "eat", "write", "swim", "study", "listen", "do", "cook",
                "sing", "draw", "dance", "rain", "snow", "cry", "sit", "stand",
                "learn", "teach", "speak", "tell", "say", "give", "take", "make", "get",
                "buy", "sell", "bring", "send", "leave", "begin", "grow", "wear", "carry",
                "arrive", "wait", "shine", "blow", "jump", "climb", "travel"
            };

        // Strictly intransitive verbs that cannot form passive voice (so "be + base" is ALWAYS missing -ing,
        // never a passive past participle like "The book was write by..." -> "was written").
        private static readonly HashSet<string> StrictlyIntransitiveProgressiveVerbs =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "happen", "rain", "snow", "go", "sleep", "cry", "laugh", "smile",
                "sit", "stand", "wait", "arrive", "shine", "swim", "walk", "talk",
                "listen", "dance", "jump", "travel"
            };

        // Pure stative/action base verbs that cannot follow "be" (e.g. "I am agree" -> "I agree", "He is know" -> "He knows")
        private static readonly Dictionary<string, string> BeStativeThirdPersonVerbs =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["agree"] = "agrees", ["disagree"] = "disagrees", ["know"] = "knows",
                ["want"] = "wants", ["need"] = "needs", ["believe"] = "believes",
                ["understand"] = "understands", ["belong"] = "belongs", ["remember"] = "remembers",
                ["forget"] = "forgets", ["hope"] = "hopes", ["wish"] = "wishes",
                ["prefer"] = "prefers", ["depend"] = "depends", ["exist"] = "exists",
                ["contain"] = "contains", ["consist"] = "consists"
            };

        private static readonly Dictionary<string, string> BeStativePastVerbs =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["agree"] = "agreed", ["disagree"] = "disagreed", ["know"] = "knew",
                ["want"] = "wanted", ["need"] = "needed", ["believe"] = "believed",
                ["understand"] = "understood", ["belong"] = "belonged", ["remember"] = "remembered",
                ["forget"] = "forgot", ["hope"] = "hoped", ["wish"] = "wished",
                ["prefer"] = "preferred", ["depend"] = "depended", ["exist"] = "existed",
                ["contain"] = "contained", ["consist"] = "consisted"
            };

        private static readonly Regex PluralQuantifierRegex = new Regex(
            @"\b(two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|many|several|few|these|those|both|[2-9]|[1-9]\d)\s+([a-zA-Z]+)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // Limit instant plural feedback to a complete object, excluding modifiers like
        // "three notebook covers" or "two apple pies".
        private static readonly HashSet<string> PossessionVerbs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "buy", "buys", "bought", "purchase", "purchases", "purchased", "own", "owns", "owned", "have", "has", "had"
        };

        private static readonly Regex CountedObjectEndingRegex = new Regex(
            @"\G(?:\s+(?:today|yesterday|last\s+(?:night|week|month|year)))?\s*(?:[.!?]|$)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex IrregularTypoRegex = new Regex(
            @"\b(childs|foots|tooths|mouses|mans|womans|sheeps|homeworks|informations|advices)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex ArticleVowelRegex = new Regex(
            @"\ba\s+(apple|orange|egg|elephant|umbrella|hour|honest|honor|honour|heir|eraser|animal|idea|English|interesting|exciting|old)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex ArticleConsonantRegex = new Regex(
            @"\b(an)\s+([a-zA-Z]+)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly HashSet<string> SilentHWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "hour", "hours", "hourly", "honest", "honestly", "honesty",
            "honor", "honour", "honorable", "honourable", "heir", "heiress", "herb", "herbal"
        };

        private static readonly HashSet<string> ConsonantSoundVowelLetterWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "university", "universities", "uniform", "uniforms", "useful", "usual", "usually",
            "unit", "units", "union", "unions", "unique", "united", "user", "users",
            "European", "Europeans", "one"
        };

        private static readonly Regex GerundAfterVerbRegex = new Regex(
            @"\b(enjoy|enjoys|enjoyed|finish|finishes|finished|practice|practices|practiced|practise|practises|practised|mind|minds|minded|avoid|avoids|avoided|suggest|suggests|suggested)\s+to\s+([a-zA-Z]+)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex IrregularComparativeTypoRegex = new Regex(
            @"\b(gooder|goodest|badder|baddest|farer|littler|manyer|mucher)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Dictionary<string, string> IrregularComparativeFixes =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["gooder"] = "better",
                ["goodest"] = "best",
                ["badder"] = "worse",
                ["baddest"] = "worst",
                ["farer"] = "farther",
                ["littler"] = "less",
                ["manyer"] = "more",
                ["mucher"] = "more"
            };

        private static readonly Regex PastMarkerRegex = new Regex(
            @"\b(yesterday|last\s+(night|week|month|year|weekend|summer|winter|monday|tuesday|wednesday|thursday|friday|saturday|sunday)|just\s+now|\d+\s+(days?|weeks?|months?|years?)\s+ago)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex SubjectVerbRegex = new Regex(
            @"\b(I|we|you|they|he|she|it)\s+([a-zA-Z]+)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex DidPastVerbRegex = new Regex(
            @"\b(did(?:\s+not|n['’]t)(?:\s+(?:I|you|he|she|it|we|they))?|did\s+(?:I|you|he|she|it|we|they))\s+([a-zA-Z]+)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex DoesThirdPersonRegex = new Regex(
            @"\b((?:does|do)(?:\s+not|n['’]t)(?:\s+(?:I|you|he|she|it|we|they))?|(?:does|do)\s+(?:I|you|he|she|it|we|they))\s+([a-zA-Z]+)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex BeBaseVerbRegex = new Regex(
            @"\b(I\s+am|I'm|I\s+was|he\s+is|he's|he\s+was|she\s+is|she's|she\s+was|it\s+is|it's|it\s+was|we\s+are|we're|we\s+were|you\s+are|you're|you\s+were|they\s+are|they're|they\s+were|what\s+is|what's|what\s+was|who\s+is|who's|who\s+was)\s+([a-zA-Z]+)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex AnyBePureVerbRegex = new Regex(
            @"\b(am|is|are|was|were)\s+([a-zA-Z]+)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex PronounBeAgreementRegex = new Regex(
            @"\b(I|you|we|they|he|she|it)\s+(am|is|are|was)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex NegativeBeStativeRegex = new Regex(
            @"\b(I|you|we|they|he|she|it)\s+(am|is|are|was|were)\s+not\s+([a-zA-Z]+)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex PerfectParticipleRegex = new Regex(
            @"\b(have|has|had)\s+(?:(?:not|never|already|just)\s+)?([a-zA-Z]+)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex PassiveParticipleRegex = new Regex(
            @"\b(?:am|is|are|was|were|be|been)\s+(?:not\s+)?([a-zA-Z]+)\s+by\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly HashSet<string> SingularNounsEndingInS = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "news", "maths", "physics", "mathematics", "economics", "linguistics", "gymnastics",
            "athletics", "progress", "glass", "grass", "success", "business", "access", "chess"
        };

        private static readonly Regex FollowingSubordinateClauseRegex = new Regex(
            @"\b(?:who|which|where|when|why|how|whether)\b|\b(?:that|if)\s+(?:I|you|we|they|he|she|it)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex DayPrepositionRegex = new Regex(
            @"\b(in|at)\s+((?:Monday|Tuesday|Wednesday|Thursday|Friday|Saturday|Sunday)s?)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex MonthSeasonPrepositionRegex = new Regex(
            @"\b(on|at)\s+(January|February|March|April|May|June|July|August|September|October|November|December|spring|summer|autumn|fall|winter)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // A bare month after a scheduling verb. Do not match "on July 4", "on May Day",
        // "a report on July" or "we agreed on July".
        private static readonly Regex ScheduledMonthRegex = new Regex(
            @"\b(?:meet|meets|met|arrive|arrives|arrived|leave|leaves|left|start|starts|started|begin|begins|began|end|ends|ended|return|returns|returned|birthday\s+is)\s+$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // Simple present is valid for a schedule. Changing only the tense is a style edit.
        private static readonly Regex DatedScheduleRegex = new Regex(
            @"\b(I|we|you|they)\s+(meet|leave|arrive|start|begin|end|return)\s+on\s+(?:January|February|March|April|May|June|July|August|September|October|November|December)\s+\d{1,2}(?:st|nd|rd|th)?\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex PartOfDayPrepositionRegex = new Regex(
            @"\b(on|at)\s+(the\s+(?:morning|afternoon|evening))\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex ClockPrepositionRegex = new Regex(
            @"\b(in|on)\s+(\d{1,2}(?::\d{2})?\s*(?:o'clock|a\.m\.|p\.m\.|am|pm))\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex ListenMissingToRegex = new Regex(
            @"\b(listen|listens|listening|listened)\s+(music|me|him|her|them|us|you|the\s+(?:teacher|radio|song|songs|story|music))\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex GoToHomeRegex = new Regex(
            @"\b(go|goes|went|going|come|comes|came|get|gets|got)\s+to\s+(home|here|there)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex WaitMissingForRegex = new Regex(
            @"\b(wait|waits|waiting|waited)\s+(me|you|him|her|us|them|the\s+(?:bus|train|teacher|car))\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex BareTransportInRegex = new Regex(
            @"\b(in)\s+(train|bus|plane|subway|bike|taxi|ship)\b(?=\s*(?:[.,!?;:\r\n]|$|\b(?:yesterday|today|tomorrow|every|last|next|with|to|from|and|but|so|together|alone)\b))",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex PlaySportTheRegex = new Regex(
            @"\b(play|plays|played|playing)\s+the\s+(basketball|football|soccer|tennis|badminton|volleyball|baseball|ping-pong|chess)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex PlayInstrumentMissingTheRegex = new Regex(
            @"\b(play|plays|played|playing)\s+(piano|violin|guitar|cello|drum|drums|flute|erhu|guzheng|saxophone|trumpet|harp)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly HashSet<string> CompoundHeadNouns = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "break", "breaks", "drive", "drives", "trip", "trips", "walk", "walks", "run", "runs",
            "flight", "flights", "meeting", "meetings", "lesson", "lessons", "class", "classes",
            "time", "times", "day", "days", "shop", "shops", "store", "stores", "bag", "bags",
            "bus", "buses", "car", "cars", "pie", "pies", "juice", "tree", "trees", "cake", "cakes",
            "room", "rooms", "card", "cards", "game", "games", "team", "teams", "teacher", "teachers",
            "student", "students", "school", "schools", "club", "clubs", "party", "parties",
            "story", "stories", "movie", "movies", "song", "songs", "photo", "photos",
            "picture", "pictures", "box", "boxes", "cup", "cups", "glass", "glasses",
            "bowl", "bowls", "plate", "plates", "hotel", "hotels", "friend", "friends",
            "book", "books", "ticket", "tickets", "shoe", "shoes", "clothes", "paper", "papers",
            "scout", "scouts", "review", "reviews", "stop", "stops", "district", "districts",
            "recommendation", "recommendations", "orchard", "orchards", "station", "stations",
            "driver", "drivers", "player", "players", "coach", "coaches", "shelf", "shelves",
            "report", "reports", "project", "projects", "center", "centers", "centre", "centres",
            "office", "offices", "building", "buildings", "garden", "gardens", "field", "fields",
            "pool", "pools", "court", "courts", "park", "parks", "hall", "halls", "gate", "gates",
            "lane", "lanes", "line", "lines", "route", "routes", "seat", "seats", "belt", "belts",
            "light", "lights", "sign", "signs", "list", "lists", "note", "notes", "page", "pages",
            "cover", "covers", "title", "titles", "author", "authors", "market", "markets",
            "farm", "farms", "factory", "factories", "uniform", "uniforms", "shirt", "shirts",
            "pair", "pairs", "set", "sets", "group", "groups", "member", "members",
            "leader", "leaders", "captain", "captains", "camp", "camps", "band", "bands",
            "choir", "choirs", "quiz", "quizzes", "test", "tests", "exam", "exams",
            "course", "courses", "rule", "rules", "plan", "plans", "map", "maps",
            "chart", "charts", "graph", "graphs", "video", "videos", "channel", "channels",
            "show", "shows", "series", "episode", "episodes", "article", "articles",
            "comment", "comments", "post", "posts", "award", "awards", "prize", "prizes",
            "medal", "medals", "match", "matches", "race", "races", "event", "events",
            "festival", "festivals", "holiday", "holidays", "vacation", "vacations"
        };

        private static readonly HashSet<string> CountableNounPluralSet =
            new HashSet<string>(CountableNounPlurals.Values, StringComparer.OrdinalIgnoreCase);

        private static readonly HashSet<string> NonCompoundSFollowers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "this", "was", "his", "its", "us", "yes", "as", "is", "has", "does",
            "ours", "yours", "theirs", "hers", "always", "sometimes", "perhaps",
            "towards", "besides", "across", "plus", "minus", "less", "thus",
            "nowadays", "afterwards", "backwards", "forwards", "upwards", "downwards",
            "outdoors", "indoors", "upstairs", "downstairs", "whereas", "unless",
            "ourselves", "yourselves", "themselves", "myself", "himself", "herself", "itself",
            "helps", "jumps", "knows", "thinks", "says", "tells", "makes", "takes",
            "gives", "gets", "buys", "sells", "sits", "stands", "cries", "smiles",
            "laughs", "sleeps", "keeps", "leaves", "puts", "brings", "hears", "feels",
            "seems", "becomes", "begins", "starts", "opens", "closes", "wins", "loses",
            "pays", "meets", "learns", "changes", "follows", "waits", "stays", "falls",
            "cuts", "sends", "builds", "grows", "holds", "moves", "calls", "tries",
            "asks", "uses", "finds", "means", "happens", "belongs", "depends", "agrees",
            "believes", "understands", "remembers", "forgets", "hopes", "wishes",
            "prefers", "contains", "consists", "exists", "arrives", "dances", "shines",
            "blows", "climbs", "drives", "flies", "draws", "cooks", "cleans", "finishes",
            "visits", "travels", "barks", "meows", "roars", "sings", "swims", "runs",
            "walks", "teaches", "washes", "enjoys", "looks"
        };

        private static readonly HashSet<string> BeVerbNounFollowUps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "time", "clothes", "room", "day", "days", "place", "area", "book", "books", "hour", "hours"
        };

        private static readonly Regex GoodBadInSkillRegex = new Regex(
            @"\b(good|bad)\s+in\s+(English|math|maths|Chinese|music|art|science|history|geography|physics|chemistry|biology|PE|sports?|basketball|football|soccer|tennis|badminton|ping-pong|volleyball|baseball|chess|games|computers?|coding|programming|swimming|singing|dancing|drawing|painting|reading|writing|cooking|running|playing|speaking|listening|studying|jumping|skating|skiing|riding|driving|fishing|climbing|acting|making|solving|learning|teaching)\b(?!\s+(?:class|classes|lesson|lessons|course|courses|exam|exams|test|tests|school|grade|club|team|competition|match|game|games)\b)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex ThereIsPluralRegex = new Regex(
            @"\b(There)\s+(is)\s+(two|three|four|five|six|seven|eight|nine|ten|many|some|several|few|lots\s+of|a\s+lot\s+of|[2-9]\d*)\s+([a-zA-Z]+)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex ThereAreSingularRegex = new Regex(
            @"\b(There)\s+(are)\s+(a|an)\s+([a-zA-Z]+)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // In "a hundred children" the article belongs to the quantity, not the subject noun.
        private static readonly Regex PluralQuantityRegex = new Regex(
            @"\G(?:few|lot|number|couple|dozen|hundred|thousand|million|billion|trillion|total\s+of|(?:great|good)\s+many|(?:large|small|great)\s+number\s+of)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex ModalNonBaseVerbRegex = new Regex(
            @"\b(can|could|should|must|will|would|may|might)\s+([a-zA-Z]+)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex WantMissingToRegex = new Regex(
            @"\b(want|wants|wanted|need|needs|needed|hope|hopes)\s+(go|eat|play|buy|see|visit|learn|read|drink|swim|watch|sing|dance|draw|write|study|be|have|make|get|come|try)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // Restrict the exception to plausible noun compounds. In "want to play games"
        // and "need to read books" a plural object is not evidence of a compound.
        private static readonly Regex ActivityNounPhraseRegex = new Regex(
            @"\G(?:(?:study|dance|play|swim)\s+(?:time|breaks?|groups?|clubs?|class(?:es)?|lessons?|rooms?|partners?|teams?|practice|sessions?|space|equipment)|study\s+(?:plans?|materials?|guides?)|dance\s+(?:music|shoes?|wear)|swim\s+(?:caps?|suits?|trunks|goggles)|watch\s+(?:batteries|bands?|straps?|repair))\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // Restrict location readings to study clauses with no object or stranded preposition.
        private static readonly Regex StudyLocationRegex = new Regex(
            @"\b(?:school|university|college|academy)\s+(which)\s+(?:I|you|he|she|we|they)\s+(?:study|studies|studied)(?<time>\s+(?:last\s+year|(?:\d+|one|two|three|four|five|six|seven|eight|nine|ten)\s+years?\s+ago))?\s*(?=[.!?]|$)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex BecauseWeatherNounRegex = new Regex(
            @"\b(because)\s+(?:the\s+)?(?:(?:heavy|bad|thick|strong|cold|hot)\s+)?(?:rain|snow|fog|wind|weather|heat|traffic)\s*(?=[.!?,]|$)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex HowManySingularRegex = new Regex(
            @"\b(how\s+many)\s+([a-zA-Z]+)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex SubjectObjectPronounStartRegex = new Regex(
            @"(?:^|[.!?]\s+)(Me)\s+(am|like|love|want|have|go|went|can|play|eat|study|live|need|think)\b",
            RegexOptions.Compiled);

        private static readonly Regex PrepSubjectPronounRegex = new Regex(
            @"\b(with|for|to|at|from)\s+(I|he|she|we|they)(?=\s*(?:[.!?,;:]|$))",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex DoubleComparativeRegex = new Regex(
            @"\bmore\s+(bigger|smaller|better|worse|faster|slower|taller|shorter|older|younger|longer|easier|harder|happier|nicer|warmer|colder|stronger|higher|heavier|lighter|cheaper|louder|quieter|richer|poorer|brighter|darker|cleaner|deeper|wider|thinner|fatter|weaker|busier|lazier|earlier|later|nearer|closer|safer|simpler|cleverer)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex ThirdPersonDontRegex = new Regex(
            @"\b(he|she|it)\s+(don['’]t|do\s+not)(?:\s+([a-zA-Z]+))?\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex PluralDoesntRegex = new Regex(
            @"\b(I|you|we|they)\s+(doesn['’]t|does\s+not)(?:\s+([a-zA-Z]+))?\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex VeryBeforeVerbRegex = new Regex(
            @"\b(I|we|you|they|he|she|it)\s+very\s+(like|likes|liked|love|loves|loved|enjoy|enjoys|enjoyed|want|wants|wanted|miss|misses|missed|hate|hates|hated|hope|hopes|hoped)\s+([^.,!?;:\r\n]{1,40})(?=[.,!?;:\r\n]|$)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex AlthoughButRegex = new Regex(
            @"\b(?:Although|Though)\b[^.!?\r\n]{2,80}?,\s*(but\s+([a-zA-Z]+))\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex BecauseSoRegex = new Regex(
            @"\bBecause\b[^.!?\r\n]{2,80}?,\s*(so\s+([a-zA-Z]+))\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex MissingBeBeforeDegreeAdjRegex = new Regex(
            @"\b(I|we|you|they|he|she|it)\s+(very|so|really|too|quite)\s+(happy|sad|tall|short|big|small|good|bad|nice|cute|kind|angry|tired|hungry|thirsty|busy|free|late|early|cold|hot|warm|cool|clever|smart|funny|friendly|excited|interested|afraid|sorry|sure|ready|healthy|strong|weak|beautiful|pretty|handsome|young|old|new|fast|slow|easy|hard|difficult|important|famous|popular|clean|dirty|quiet|noisy|rich|poor|full|empty|right|wrong|fine|well|ok|okay)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex HaveYearsOldRegex = new Regex(
            @"\b(I|we|you|they|he|she|it)\s+(have|has|had)\s+(\d{1,2}|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|thirteen|fourteen|fifteen|sixteen|seventeen|eighteen|nineteen|twenty)\s+(years?\s+old)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex DirectWhUninvertedRegex = new Regex(
            @"(?:^|[.!?]\s+)(Where|What|When|Why|How|Who)\s+(I|you|he|she|it|we|they)\s+(am|is|are|was|were|can|will|would|should|could)\b(?=[^.!?\r\n]*\?)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex PossessiveSpeakingEnglishRegex = new Regex(
            @"\b(my|your|his|her|our|their)\s+(speaking|writing)\s+(English)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex NegativeFronting = new Regex(
            @"(?:^|[.!?]\s+)(?:rarely|seldom|never)\s+(I|we|you|they|he|she|it)\s+(have|has|had)\s+(?=[a-z]+ed\b|(?:been|seen|heard|felt|known|found|done|gone|read|met|taken|written|spoken|come|made|thought|had)\b)",
            RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.Compiled);

        private static readonly Regex IndirectDoInversion = new Regex(
            @"\b(?:tell me|show me|ask(?:ed)? me|know|knows|knew|wonder(?:s|ed)?|understand|remember)\s+(?:where|when|why|how(?: much| long| often| far)?)\s+(do|does|did)\s+((?:the|a|an|my|your|his|her|our|their)\s+[a-z]+|I|we|you|they|he|she|it)\s+([a-z]+)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Dictionary<string, (string Present, string Past)> QuestionVerbs =
            new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase)
            {
                ["leave"] = ("leaves", "left"), ["stop"] = ("stops", "stopped"), ["cost"] = ("costs", "cost"),
                ["start"] = ("starts", "started"), ["end"] = ("ends", "ended"), ["open"] = ("opens", "opened"),
                ["close"] = ("closes", "closed"), ["arrive"] = ("arrives", "arrived"), ["begin"] = ("begins", "began"),
                ["live"] = ("lives", "lived"), ["mean"] = ("means", "meant"), ["take"] = ("takes", "took")
            };

        internal static IEnumerable<GrammarCorrection> EmbeddedQuestionEdits(string text)
        {
            foreach (Match m in IndirectDoInversion.Matches(text))
            {
                Group aux = m.Groups[1], subject = m.Groups[2], verb = m.Groups[3];
                string form = verb.Value;
                bool past = aux.Value.Equals("did", StringComparison.OrdinalIgnoreCase);
                bool singular = aux.Value.Equals("does", StringComparison.OrdinalIgnoreCase);
                if (QuestionVerbs.TryGetValue(form, out var forms))
                    form = past ? forms.Past : singular ? forms.Present : form;
                else if (past ? !PastTenseVerbs.TryGetValue(form, out form) :
                         singular ? !ThirdPersonSingularVerbs.TryGetValue(form, out form) : !ThirdPersonSingularVerbs.ContainsKey(form))
                    continue;
                int length = verb.Index + verb.Length - aux.Index;
                yield return new GrammarCorrection(aux.Index, length, text.Substring(aux.Index, length),
                    subject.Value + " " + form, "语序", "间接问句用陈述语序，去掉疑问助动词，谓语根据主语和时态变化。");
            }
        }

        private static readonly Regex IndirectBeInversionRegex = new Regex(
            @"\b(?:tell\s+me|show\s+me|(?:I|you|he|she|we|they)\s+(?:know|knows|wonder|wonders|understand|understands|remember|remembers)|do\s+you\s+know)\s+(?:where|when|why|how)\s+(is|are|was|were|am)\s+((?:the|a|an|my|your|his|her|our|their)\s+[a-zA-Z]+|I|you|he|she|it|we|they)\b(?=\s*(?:[?!.;,]|$))",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex GerundObjectPrefixRegex = new Regex(
            @"\b(?:appreciate|appreciates|appreciated|resent|resents|resented|mind|minds|minded|enjoy|enjoys|enjoyed|remember|remembers|remembered|imagine|imagines|imagined|dislike|dislikes|disliked|(?:object|objects|objected)\s+to|(?:insist|insists|insisted)\s+on)\s+$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex InformalExamSlangRegex = new Regex(
            @"\b(gonna|wanna|gotta|kinda|sorta|dunno)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // Zero-ambiguity Middle/High School (中高考) exam syntax patterns
        private static readonly Regex ThereHavePluralRegex = new Regex(
            @"\b(There)\s+(have)\s+(many|some|several|few|lots\s+of|a\s+lot\s+of|two|three|four|five|six|seven|eight|nine|ten|[2-9]\d*|[a-zA-Z]+s)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex HumanBeUsedToBaseRegex = new Regex(
            @"\b(I\s+am|I['’]m|I\s+was|he\s+is|he['’]s|he\s+was|she\s+is|she['’]s|she\s+was|we\s+are|we['’]re|we\s+were|you\s+are|you['’]re|you\s+were)\s+(used\s+to)\s+([a-zA-Z]+)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex UncountableIndefiniteArticleRegex = new Regex(
            @"\b(an?)\s+((?:great|good|much|big|useful|important|helpful|valuable|new|nice|bad|heavy)\s+)?(progress|advice|information|homework|furniture|luggage|baggage|equipment|weather|news)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly HashSet<string> UncountableCompoundHeadBlockers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "report", "reports", "desk", "desks", "center", "centers", "centre", "centres",
            "forecast", "forecasts", "assignment", "assignments", "sheet", "sheets", "check", "checks",
            "bar", "bars", "update", "updates", "item", "items", "piece", "pieces",
            "store", "stores", "shop", "shops", "program", "programs", "channel", "channels",
            "agency", "agencies", "room", "rooms", "station", "stations", "system", "systems",
            "service", "services", "technology", "conference", "story", "stories", "article", "articles"
        };

        private static readonly Regex OpenCloseApplianceRegex = new Regex(
            @"\b(open|close)\s+(the\s+(?:light|lights|lamp|lamps|TV|television|radio|fan|fans|heater|air\s+conditioner))\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex OneOfPluralAreRegex = new Regex(
            @"\b(One\s+of\s+(?:my|your|his|her|our|their|the|these|those)\s+(?:[a-zA-Z]+\s+)?[a-zA-Z]+s)\s+(are|were)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex IfIAmWouldRegex = new Regex(
            @"\b(If\s+I)\s+(am)\b(?=[^.!?\r\n]{1,45},\s*I\s+(?:would|['’]d|could)\b)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex HowAnExclamationRegex = new Regex(
            @"(?:^|[.!?]\s+)(How)\s+(?:a|an)\s+[a-zA-Z]+\s+[a-zA-Z]+(?:\s+[a-zA-Z]+)?\s+(?:it|he|she|this|that)\s+(?:is|was)\s*!",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex SeeingFromVantageRegex = new Regex(
            @"(?:^|[.!?]\s+)(Seeing)\s+from\s+(?:the\s+)?(?:top|hill|mountain|space|sky|window|distance|outside|inside|above|plane|air)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex ComparingWithParticipleRegex = new Regex(
            @"(?:^|[.!?]\s+)(Comparing)\s+(?:with|to)\b(?=[^.!?\r\n]{1,65},)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex NonRestrictiveThatRegex = new Regex(
            @"(?:^|[.!?]\s+)((?:My|Your|His|Her|Our|Their)\s+(?:father|mother|sister|brother|teacher|friend|uncle|aunt|grandmother|grandfather|boss|neighbor|coach)|[A-Z][a-zA-Z]{2,}(?:\s+[A-Z][a-zA-Z]+)?),\s+(that)\s+(?:is|was|are|were|has|had|lives|lived|works|worked|lies|stands|came|became|won)\b(?=[^.!?\r\n]{1,65},)",
            RegexOptions.Compiled);

        private static readonly HashSet<string> NonRestrictiveTransitionBlockers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "However", "Therefore", "Meanwhile", "Besides", "Moreover", "Instead", "Indeed",
            "Otherwise", "Nevertheless", "Anyway", "Still", "Actually", "Finally", "First",
            "Second", "Third", "Well", "Yes", "No", "Sure", "Look", "Wait", "Listen", "Today", "Yesterday"
        };

        private static readonly Regex ItIsHighTimePresentRegex = new Regex(
            @"\bIt\s+is\s+(?:high|about)\s+time\s+(?:that\s+)?(?:I|we|you|they|he|she|students|people|everyone)\s+(take|go|start|begin|stop|make|do|get|have|leave|learn|study|work|protect|solve|change|build|pay|act|think|realize|focus|face)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Dictionary<string, string> HighTimeVerbToPast =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["take"] = "took", ["go"] = "went", ["start"] = "started", ["begin"] = "began",
                ["stop"] = "stopped", ["make"] = "made", ["do"] = "did", ["get"] = "got",
                ["have"] = "had", ["leave"] = "left", ["learn"] = "learned", ["study"] = "studied",
                ["work"] = "worked", ["protect"] = "protected", ["solve"] = "solved", ["change"] = "changed",
                ["build"] = "built", ["pay"] = "paid", ["act"] = "acted", ["think"] = "thought",
                ["realize"] = "realized", ["focus"] = "focused", ["face"] = "faced"
            };

        private static readonly Regex OnlyClauseUninvertedRegex = new Regex(
            @"(?:^|[.!?]\s+)Only\s+(?:when|after|if|then|by\s+[a-zA-Z]+ing)\s+(?![^.!?\r\n]*\b(?:did|do|does|can|could|will|would|had|have|has|was|were)\s+(?:I|we|you|they|he|she|it)\b)[^,;.!?\r\n]{2,50}\b(I|we|you|they|he|she|it)\s+(realized|understood|knew|found|noticed|discovered|learned|saw|felt|remembered|regretted|recognized|got|became|came|went|started|began|stopped|finished|decided|agreed|succeeded|managed|solved)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Dictionary<string, string> OnlyInversionPastToBase =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["realized"] = "realize", ["understood"] = "understand", ["knew"] = "know", ["found"] = "find",
                ["noticed"] = "notice", ["discovered"] = "discover", ["learned"] = "learn", ["saw"] = "see",
                ["felt"] = "feel", ["remembered"] = "remember", ["regretted"] = "regret", ["recognized"] = "recognize",
                ["got"] = "get", ["became"] = "become", ["came"] = "come", ["went"] = "go",
                ["started"] = "start", ["began"] = "begin", ["stopped"] = "stop", ["finished"] = "finish",
                ["decided"] = "decide", ["agreed"] = "agree", ["succeeded"] = "succeed", ["managed"] = "manage", ["solved"] = "solve"
            };

        private static readonly Regex CorrelativePronounBeRegex = new Regex(
            @"\b(?:Neither\s+[^.!?\r\n]{1,35}\bnor|Either\s+[^.!?\r\n]{1,35}\bor)\s+(I|he|she|it|you|we|they)\s+(am|is|are)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex PastCounterfactualRegex = new Regex(
            @"\bIf\s+[^,.\r\n]{2,55}\bhad\s+(?:not\s+)?[a-zA-Z]+[^,.\r\n]{0,35},\s*(?:I|we|you|they|he|she|it)\s+(would|could|might)\s+(pass|win|finish|get|buy|see|go|come|arrive|catch|make|take|find|call|tell|help|save|avoid|solve|succeed)\b(?=[^.!?\r\n]{0,45}\b(?:yesterday|last\s+(?:night|week|month|year)|ago|then|that\s+(?:day|night|morning|afternoon))\b)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Dictionary<string, string> CounterfactualBaseToParticiple =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["pass"] = "passed", ["win"] = "won", ["finish"] = "finished", ["get"] = "got",
                ["buy"] = "bought", ["see"] = "seen", ["go"] = "gone", ["come"] = "come",
                ["arrive"] = "arrived", ["catch"] = "caught", ["make"] = "made", ["take"] = "taken",
                ["find"] = "found", ["call"] = "called", ["tell"] = "told", ["help"] = "helped",
                ["save"] = "saved", ["avoid"] = "avoided", ["solve"] = "solved", ["succeed"] = "succeeded"
            };

        private static readonly Regex InOrderToNotRegex = new Regex(
            @"\b(in\s+order)\s+(to\s+not)\s+([a-zA-Z]+)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex SuchManyMuchRegex = new Regex(
            @"\b(such)\s+(?:many|much|few|little\s+(?:time|money|water|work|hope|help|effort|information|food))\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex NoUseGoodToVerbRegex = new Regex(
            @"\bIt\s+(?:is|was)\s+no\s+(?:use|good)\s+(to\s+([a-zA-Z]+))\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex DependsOnIfRegex = new Regex(
            @"\b(?:depend|depends|depended|depending)\s+on\s+(if)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex MarryWithRegex = new Regex(
            @"\b((?:marry|marries|married|marrying)\s+with)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex ReturnBackRegex = new Regex(
            @"\b((?:return|returns|returned|returning)\s+back)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex EnterIntoPhysicalRegex = new Regex(
            @"\b((?:enter|enters|entered|entering)\s+into)(?=\s+(?:the|a|an|my|your|his|her|our|their|this|that)\s+(?:room|classroom|hall|house|home|office|building|school|park|library|garden|shop|store|museum|theater|theatre|cinema|stadium|hospital|station|kitchen|bedroom|forest|city|village)\b)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex GivingMoreTimeRegex = new Regex(
            @"(?:^|[.!?]\s+)(Giving)\s+more\s+(?:time|attention|money|help|support|chance|chances),",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex LosingInThoughtRegex = new Regex(
            @"(?:^|[.!?]\s+)(Losing)\s+in\s+(?:thought|deep\s+thought|wonder|admiration|the\s+forest|the\s+crowd),",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex SuperlativeWhatRegex = new Regex(
            @"\bthe\s+(?:best|worst|most\s+[a-zA-Z]+|[a-zA-Z]{3,}est)\s+[a-zA-Z]+\s+(what)\s+(?:I|you|he|she|we|they)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex MissingTheSuperlativeNounRegex = new Regex(
            @"\b(?:is|was)\s+((?:highest|tallest|longest|largest|biggest|smallest|deepest|widest|oldest|youngest|fastest|slowest|richest|poorest|strongest|weakest|best|worst|hottest|coldest|heaviest|lightest)\s+(?:mountain|river|ocean|lake|city|country|island|desert|building|tower|bridge|wall|animal|bird|planet|star|student|boy|girl|player|runner|school|book|movie|film|song|story|part|way|thing|day|season|month|place))\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex LittleUninvertedRegex = new Regex(
            @"(?:^|[.!?]\s+)Little\s+(I|we|you|they|he|she)\s+(knew|realized|understood|expected|imagined|thought|dreamed|suspected|cared|noticed)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Dictionary<string, string> LittlePastToBase =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["knew"] = "know", ["realized"] = "realize", ["understood"] = "understand",
                ["expected"] = "expect", ["imagined"] = "imagine", ["thought"] = "think",
                ["dreamed"] = "dream", ["suspected"] = "suspect", ["cared"] = "care", ["noticed"] = "notice"
            };

        private static readonly Regex CleftTimeWhenRegex = new Regex(
            @"\bIt\s+was\s+(?:yesterday|last\s+(?:night|week|month|year)|this\s+morning|that\s+(?:day|night|morning|afternoon|evening)|in\s+\d{4})\s+(when)\s+(?:I|you|he|she|it|we|they)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex DurationPluralAreARegex = new Regex(
            @"\b(?:Two|Three|Four|Five|Six|Seven|Eight|Nine|Ten|Twenty|Thirty|Fifty|Hundred|\d+)\s+(?:years|months|weeks|days|hours|minutes|seconds|dollars|yuan|pounds|miles|kilometers|metres|meters|kilograms)\s+(are|were)\s+(?:a|an)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex AsWellAsAgreementRegex = new Regex(
            @"\b(?:The|My|Your|His|Her|Our|Their|This|That)\s+(?:teacher|student|boy|girl|man|woman|manager|doctor|father|mother|brother|sister|leader|captain|coach|principal|writer|singer|actor|player|author|driver|worker|dog|cat)\s+(?:as\s+well\s+as|together\s+with|along\s+with)\s+(?:the|his|her|my|your|our|their|these|those|all\s+the)\s+[a-zA-Z]+s\s+(are|were)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex HaveObjBaseVerbRegex = new Regex(
            @"\b(?:have|has|had|get|gets|got)\s+(?:my|your|his|her|our|their|the)\s+(?:hair|bike|bicycle|car|watch|phone|computer|laptop|tooth|teeth|shoes|clothes|coat|room|house|window|door|homework|essay|paper|report|eyes|bag)\s+(repair|fix|clean|wash|paint|check|print|mend|pull|examine|deliver|translate|type)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Dictionary<string, string> RegularRepairParticiples =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["repair"] = "repaired", ["fix"] = "fixed", ["clean"] = "cleaned", ["wash"] = "washed",
                ["paint"] = "painted", ["check"] = "checked", ["print"] = "printed", ["mend"] = "mended",
                ["pull"] = "pulled", ["examine"] = "examined", ["deliver"] = "delivered", ["translate"] = "translated",
                ["type"] = "typed", ["finish"] = "finished", ["complete"] = "completed", ["solve"] = "solved",
                ["build"] = "built", ["plant"] = "planted", ["water"] = "watered", ["protect"] = "protected",
                ["keep"] = "kept", ["follow"] = "followed", ["obey"] = "obeyed", ["send"] = "sent",
                ["publish"] = "published", ["lock"] = "locked", ["close"] = "closed",
                ["hand in"] = "handed in", ["turn in"] = "turned in"
            };

        private static readonly Regex InanimateModalActiveRegex = new Regex(
            @"\b(?:The|My|Your|His|Her|Our|Their|This|That)\s+(?:homework|housework|work|task|project|report|essay|letter|room|classroom|window|door|bridge|road|problem|question|rule|rules|car|bike|bicycle|book|books|trees|flowers)\s+(?:must|should|can|could|may|might|will|would)\s+(finish|complete|solve|clean|repair|fix|paint|build|plant|water|protect|keep|follow|obey|check|hand\s+in|turn\s+in|send|deliver|publish|wash|lock|close)\b(?=\s+(?:before|by|on|in|at|after|today|tomorrow|soon|immediately|carefully|properly|every|well)|(?:\s*[.!?]|$))",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex WithObjActiveParticipleRegex = new Regex(
            @"\bWith\s+(?:the|this|that|all\s+the)\s+(?:problem|problems|work|task|tasks|homework|question|questions|matter|issue|issues|project|job|exam|test)\s+(solving|finishing|completing|settling|fixing)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Dictionary<string, string> IngToPassiveParticiple =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["solving"] = "solved", ["finishing"] = "finished", ["completing"] = "completed",
                ["settling"] = "settled", ["fixing"] = "fixed"
            };

        private static readonly Regex TwoOneAndAnotherRegex = new Regex(
            @"\btwo\s+[a-zA-Z]+s\b[^.!?\r\n]{0,30}[.!?]\s+One\s+(?:is|was)\s+[^,.\r\n]{1,25}\band\s+(another)\s+(?:is|was)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex WouldRatherBaseRegex = new Regex(
            @"\bwould\s+rather\s+(?:you|he|she|we|they)\s+(come|go|stay|leave|start|finish|tell|ask|wait|meet|call|help|study|work|buy|bring|take|give|see|do|have)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Dictionary<string, string> WouldRatherBaseToPast =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["come"] = "came", ["go"] = "went", ["stay"] = "stayed", ["leave"] = "left",
                ["start"] = "started", ["finish"] = "finished", ["tell"] = "told", ["ask"] = "asked",
                ["wait"] = "waited", ["meet"] = "met", ["call"] = "called", ["help"] = "helped",
                ["study"] = "studied", ["work"] = "worked", ["buy"] = "bought", ["bring"] = "brought",
                ["take"] = "took", ["give"] = "gave", ["see"] = "saw", ["do"] = "did", ["have"] = "had"
            };

        private static readonly Regex AndSoUninvertedRegex = new Regex(
            @"^([A-Z][a-zA-Z]+)\b[^.!?\r\n]{3,60},\s+and\s+(so\s+(I|you|he|she|we|they)\s+(do|does|did|am|is|are|was|were|can|will|have|has))\s*(?=[.!?\r\n]|$)",
            RegexOptions.Compiled);

        private static readonly Regex TheDayWhichMetRegex = new Regex(
            @"\bthe\s+(?:day|year|night|morning|evening|week|month|summer|winter|time|moment)\s+(which)\s+(?:I|you|he|she|we|they)\s+(?:first\s+)?(?:met|arrived|left|came|went|graduated|moved|started|began|lived|stayed|worked|studied|was\s+born|were\s+born)\b(?=\s*(?:[.!?,]|$))",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex ReasonBecauseRegex = new Regex(
            @"\bthe\s+reason\s+(because)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex SentenceInitialIfOrNotRegex = new Regex(
            @"(?:^|[.!?]\s+)(If)\s+[^.!?\r\n]{2,45}\bor\s+not\s+(?:is|was|remains|depends|matters)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex FindThatAdjToRegex = new Regex(
            @"\b(?:find|finds|found|make|makes|made|think|thinks|thought|feel|feels|felt|consider|considers|considered)\s+(that)\s+(?:(?:very|quite|so|too|really|rather|extremely)\s+)?(?:difficult|hard|easy|impossible|possible|important|necessary|useful|helpful|interesting|exciting|boring|clear|strange|funny|pleasant|comfortable|dangerous|safe|wise|foolish|wrong|right|better|best)\s+to\s+[a-zA-Z]+\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex ReportedSpeechWillNextDayRegex = new Regex(
            @"\b(?:said|told\s+(?:me|us|him|her|them)|thought|believed|hoped|promised|knew)\s+(?:that\s+)?(?:I|we|you|they|he|she|it)\s+(will)\s+[a-zA-Z]+\b(?=[^.!?\r\n]{0,40}\b(?:the\s+next\s+(?:day|week|month|year)|the\s+following\s+(?:day|week|month|year)|two\s+days\s+later)\b)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex IrregularPossessiveTypoRegex = new Regex(
            @"\b(childrens|mens|womens|peoples|mices|geeses|feets|teethes)'(?!\w)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Dictionary<string, string> IrregularPossessiveFixes =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["childrens"] = "children's", ["mens"] = "men's", ["womens"] = "women's",
                ["peoples"] = "people's", ["mices"] = "mice's", ["geeses"] = "geese's",
                ["feets"] = "feet's", ["teethes"] = "teeth's"
            };

        private static readonly Regex EnjoyObjectPronounRegex = new Regex(
            @"\b(I|we|you|they|he|she)\s+(?:really\s+|greatly\s+)?(?:enjoy|enjoys|enjoyed)\s+(me|us|you|them|him|her)(?=\s+(?:at|in|on|during|very|a\s+lot|so\s+much|yesterday|today|last|this)\b|\s*[.!?,;:]|$)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex HelpYouToFoodRegex = new Regex(
            @"(?:^|[.!?]\s+)(?:Please\s+)?Help\s+(you)\s+to\s+(?:some|more|a|an|the|another|anything)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex CardinalFloorOrdinalRegex = new Regex(
            @"\b(?:on|to|at)\s+the\s+(one|two|three|four|five|six|seven|eight|nine|ten)\s+(floor|grade|prize|place|row|line|attempt|try|step|day|week|month|year|time)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Dictionary<string, string> SmallCardinalsToOrdinals =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["one"] = "first", ["two"] = "second", ["three"] = "third", ["four"] = "fourth",
                ["five"] = "fifth", ["six"] = "sixth", ["seven"] = "seventh", ["eight"] = "eighth",
                ["nine"] = "ninth", ["ten"] = "tenth"
            };

        private static readonly Regex BuyForIndirectObjectRegex = new Regex(
            @"\b(?:buy|buys|bought|buying|cook|cooks|cooked|bake|baked|order|ordered|choose|chose)\s+(?:a|an|the|some|my|his|her|their|our)\s+(?:[a-z]+\s+){0,2}(?:watch|gift|present|book|toy|bike|bicycle|car|dress|coat|shirt|shoes|flowers|cake|meal|dinner|lunch|breakfast|coffee|tea|drink|bag|phone|computer|ring|necklace|scarf|hat|sweater)\s+(to)\s+(?:me|him|her|us|them|my|his|her|our|their|[A-Z][a-z]+)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex NoBeImperativeRegex = new Regex(
            @"(?:^|[.!?]\s+)(No|Not)\s+be\s+(?:late|afraid|shy|nervous|silly|rude|noisy|careless|angry|worried|sad|lazy|noisy)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex ImperativeAndNegativeOutcomeRegex = new Regex(
            @"(?:^|[.!?]\s+)(?:Hurry\s+up|Be\s+quick|Work\s+hard|Study\s+hard|Run\s+fast|Leave\s+now|Start\s+early|Take\s+a\s+taxi),\s+(and)\s+you\s+(?:will|'ll)\s+(?:miss|fail|lose|be\s+late)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex SemiNegativeTagQuestionRegex = new Regex(
            @"\b(?:hardly|seldom|rarely|never|scarcely|barely)\b[^.!?,?\r\n]{1,50},\s+(doesn't|don't|didn't|isn't|aren't|wasn't|weren't|can't|won't|hasn't|haven't|hadn't)\s+(?:he|she|it|they|we|you|I)\s*\?",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Dictionary<string, string> NegativeTagToPositiveAux =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["doesn't"] = "does", ["don't"] = "do", ["didn't"] = "did",
                ["isn't"] = "is", ["aren't"] = "are", ["wasn't"] = "was", ["weren't"] = "were",
                ["can't"] = "can", ["won't"] = "will", ["hasn't"] = "has", ["haven't"] = "have", ["hadn't"] = "had"
            };

        private static readonly Regex LetsTagQuestionRegex = new Regex(
            @"(?:^|[.!?]\s+)Let['’]s\b[^.!?,?\r\n]{1,60},\s+(will\s+you|won't\s+you|don't\s+we|do\s+we)\s*\?",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex InanimatePastPerfectActiveRegex = new Regex(
            @"\b(?:The|This|That|Our|His|Her|Their|All\s+the)\s+(?:[a-z]+\s+)?(?:report|project|bridge|building|homework|work|task|house|classroom|road|letter|article|paper|experiment|plan|book|meal|dinner|room|car|machine|test|exam)\s+(had\s+(?:already\s+)?)(finished|completed|built|repaired|cleaned|written|printed|solved|published|destroyed|broken|stolen|sent|delivered|prepared)\b(?!\s+(?:a|an|the|my|his|her|our|their|its|some|all|this|that)\b)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex CompletedObjParticipleRegex = new Regex(
            @"(?:^|[.!?]\s+)(Finished|Completed|Written|Eaten|Done|Read|Received)\s+(?:his|her|my|our|their|the|this|that|a|an)\s+[a-z]+(?:\s+[a-z]+){0,2},\s+(?:[A-Z][a-z]+|he|she|they|we|I)\b",
            RegexOptions.Compiled);

        private static readonly Regex PassivePerceptionMissingToRegex = new Regex(
            @"\b(?:was|were|is|are|been)\s+(?:seen|heard|watched|noticed|observed|made)\s+(enter|leave|go|come|run|cry|laugh|work|copy|clean|finish|read|write|speak|play|take|open|close|stand|sit|walk|sing|dance|study|do|stay|wait|help|give|tell|say|buy|eat|drink)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex OnlyFindingUnexpectedRegex = new Regex(
            @",\s+only\s+(finding|learning|discovering|seeing|hearing)\s+(?:that\s+)?(?:the|a|an|he|she|they|it|his|her|their|nobody|no\s+one)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Dictionary<string, string> UnexpectedIngToInfinitive =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["finding"] = "to find", ["learning"] = "to learn",
                ["discovering"] = "to discover", ["seeing"] = "to see", ["hearing"] = "to hear"
            };

        private static readonly Regex TimeWeatherPermittedRegex = new Regex(
            @"(?:^|[.!?]\s+)(?:Time|Weather)\s+(permitted)\s*,",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex AbsoluteWorkFinishingRegex = new Regex(
            @"(?:^|[.!?]\s+)(?:All\s+the|The|His|Her|My|Our|Their)\s+(?:work|homework|task|tasks|job|project|meeting|class|exam|test|experiment|problem|problems|letter|letters|report|reports|preparations?)\s+(finishing|completing|solving|doing|preparing|settling)\s*,",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Dictionary<string, string> AbsoluteIngToParticiple =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["finishing"] = "finished", ["completing"] = "completed", ["solving"] = "solved",
                ["doing"] = "done", ["preparing"] = "prepared", ["settling"] = "settled"
            };

        private static readonly Regex ReducedClauseAskingPassiveRegex = new Regex(
            @"(?:^|[.!?]\s+)(?:When|While|If|Once|Although|Though)\s+(asking)\s+(?:about|for|whether|if|why|how|what|where)\b[^.!?\r\n]{1,40},\s+(?:he|she|they|I|we|[A-Z][a-z]+)\s+(?:remained|stayed|kept|smiled|nodded|cried|blushed|hesitated|refused|felt|looked|answered|replied|became|said)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex ReducedClausePassiveParticipleRegex = new Regex(
            @"(?:^|[.!?]\s+)(?:When|While|If|Unless|Once|Although|Though)\s+(inviting|punishing|praising|blaming|criticizing|interviewing|questioning|examining|warning|reminding)\s+(?:to|for|by|about|of|in|at)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Dictionary<string, string> ReducedIngToPastParticiple =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["asking"] = "asked", ["inviting"] = "invited", ["punishing"] = "punished",
                ["praising"] = "praised", ["blaming"] = "blamed", ["criticizing"] = "criticized",
                ["interviewing"] = "interviewed", ["questioning"] = "questioned",
                ["examining"] = "examined", ["warning"] = "warned", ["reminding"] = "reminded"
            };

        private static readonly Regex AsConcessionArticleRegex = new Regex(
            @"^(A|An)\s+([a-z]+)\s+as\s+(?:he|she|it|I|we|they|you)\s+(?:is|am|are|was|were)\s*,",
            RegexOptions.Compiled);

        private static readonly Regex HardlyThanRegex = new Regex(
            @"\b(?:Hardly|Scarcely)\s+(?:had|did)\b[^.!?\r\n]{2,70}?\s+(than)\s+",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex NoSoonerUninvertedRegex = new Regex(
            @"(?:^|[.!?]\s+)(No\s+sooner)\s+(I|you|he|she|it|we|they)\s+(had|did)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex NotUntilUninvertedRegex = new Regex(
            @"(?:^|[.!?]\s+)Not\s+until\s+(?:midnight|noon|yesterday|then|dawn|dusk|dark|today|tonight|last\s+[a-z]+|the\s+[a-z]+(?:\s+[a-z]+){0,2}|\d{1,2}\s*(?:o'clock|a\.?m\.?|p\.?m\.?))\s+(the\s+[a-z]+|I|you|he|she|it|we|they|[A-Z][a-z]+)\s+([a-z]+)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Dictionary<string, string> InversionPastToBase =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["stopped"] = "stop", ["realized"] = "realize", ["arrived"] = "arrive",
                ["began"] = "begin", ["started"] = "start", ["ended"] = "end",
                ["knew"] = "know", ["understood"] = "understand", ["found"] = "find",
                ["fell"] = "fall", ["slept"] = "sleep", ["returned"] = "return",
                ["left"] = "leave", ["noticed"] = "notice", ["disappeared"] = "disappear",
                ["ran"] = "run", ["spoke"] = "speak", ["worked"] = "work", ["played"] = "play",
                ["sang"] = "sing", ["danced"] = "dance", ["walked"] = "walk", ["moved"] = "move",
                ["grew"] = "grow", ["flew"] = "fly", ["drove"] = "drive", ["swam"] = "swim",
                ["wrote"] = "write", ["shouted"] = "shout", ["cried"] = "cry", ["laughed"] = "laugh",
                ["went"] = "go", ["came"] = "come", ["saw"] = "see", ["heard"] = "hear"
            };

        private static readonly Regex LocativeFullInversionAgreementRegex = new Regex(
            @"(?:^|[.!?]\s+)(?:On|In|At|Under|Behind|Near|Beside|Outside|Inside|In\s+front\s+of|At\s+the\s+foot\s+of|At\s+the\s+top\s+of|By)\s+the\s+[a-z]+(?:\s+[a-z]+)?\s+(hangs|stands|lies|sits|lives|grows|remains|comes|is|was)\s+(?:two|three|four|five|six|seven|eight|nine|ten|many|several|some|a\s+few|a\s+lot\s+of|lots\s+of|numerous)\s+(?:[a-z]+\s+){0,2}[a-z]+s\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Dictionary<string, string> SingularToPluralFullInversionVerbs =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["hangs"] = "hang", ["stands"] = "stand", ["lies"] = "lie", ["sits"] = "sit",
                ["lives"] = "live", ["grows"] = "grow", ["remains"] = "remain", ["comes"] = "come",
                ["is"] = "are", ["was"] = "were"
            };

        private static readonly Regex SoAdvUninvertedRegex = new Regex(
            @"(?:^|[.!?]\s+)So\s+(?:fast|hard|loudly|quickly|early|well|clearly|bravely|angrily|deeply|excitedly|quietly|heavily|slowly|much|little)\s+(I|you|he|she|it|we|they|[A-Z][a-z]+)\s+([a-z]+)\s+that\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex TreatAsIfOwnChildRegex = new Regex(
            @"\btreats?\s+[^.!?\r\n]{1,40}\s+as\s+(?:if|though)\s+(?:he|she|it)\s+(is)\s+(?:his|her|their|my|our)\s+own\s+(?:child|son|daughter|kid|brother|sister|family|mother|father)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex NoMatterWhoSubjectClauseRegex = new Regex(
            @"(?:^|[.!?]\s+)(No\s+matter\s+(who|what|which))\s+[^,!?.]{3,60}?\s+(?:will|shall|must|should|can|may|is|was|are|were|has|have|gets|receives|deserves)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex InitialWhichKnownToAllRegex = new Regex(
            @"(?:^|[.!?]\s+)(Which)\s+(?:is\s+(?:well\s+)?known\s+to\s+(?:all|everyone|us)|is\s+often\s+the\s+case|is\s+reported|is\s+expected|we\s+all\s+know)\s*,",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex AbstractStageWhichRegex = new Regex(
            @"\b(?:reached|reach|at|in|to)\s+a\s+(?:stage|point|situation|case)\s+(which)\s+(?:we|they|you|he|she|I|people|students)\s+(?:must|should|have\s+to|had\s+to|need\s+to|can|could)\s+[a-z]+\s+(?:a|an|the|our|their|his|her|my|this|that)\s+[a-z]+\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex ItIsQualityForSbRegex = new Regex(
            @"\bIt\s+(?:is|was)\s+(?:(?:very|so|really|quite|too)\s+)?(?:kind|nice|polite|rude|impolite|clever|smart|wise|foolish|silly|stupid|brave|careless|generous|selfish|thoughtful|considerate|honest|cruel|mean|sweet)\s+(for)\s+(?:you|him|her|them|us|me|[A-Z][a-z]+)\s+to\s+[a-z]+\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex ItWasDurationWhenRegex = new Regex(
            @"\bIt\s+(?:was|will\s+be)\s+(?:not\s+long|a\s+long\s+time|(?:two|three|four|five|six|seven|eight|nine|ten|\d+)\s+(?:years|months|weeks|days|hours|minutes))\s+(when)\s+(?:he|she|they|we|I|it|the\s+[a-z]+|[A-Z][a-z]+)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex ThingSpentMoneyRegex = new Regex(
            @"\b(?:This|That|The|My|His|Her|Our|Their)\s+(?:[a-z]+\s+){0,2}(?:book|dictionary|watch|bike|bicycle|car|phone|computer|laptop|coat|dress|shirt|jacket|shoes|bag|ticket|house|apartment|camera|toy|pen|gift|present|meal|trip|journey|project|repair)\s+(spent)\s+(?:me|him|her|us|them|you|[A-Z][a-z]+)\s+[a-z0-9$¥£€]+",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex CausalCommaSpliceRegex = new Regex(
            @"^(I|He|She|We|They|[A-Z][a-z]+)\s+(?:was|were|is|are|felt)\s+(?:(?:very|so|too|really|quite|extremely)\s+)?(?:tired|hungry|thirsty|busy|sick|ill|sleepy|cold|hot|late|bored|exhausted|worried|weak)(,\s+)(he|she|I|we|they)\s+(?:went|stayed|ate|drank|slept|rested|left|stopped|decided|took|called|asked|had|got|made|came|ran|walked|sat|lay)\b",
            RegexOptions.Compiled);

        private static readonly Regex BothOfThreePlusRegex = new Regex(
            @"\b(Both)\s+of\s+(?:the|my|his|her|our|their|these|those)\s+(?:three|four|five|six|seven|eight|nine|ten|[3-9]|\d{2,})\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex NoneOfTwoRegex = new Regex(
            @"\b(None)\s+of\s+(?:the|my|his|her|our|their|these|those)\s+two\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex AFewUncountableRegex = new Regex(
            @"\b(a\s+few)\s+(?:water|milk|juice|coffee|tea|bread|meat|rice|sugar|salt|oil|rain|snow|air|paper|money|time|homework|news|advice|information|music|progress|experience|furniture|luggage)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex LittlePluralCountableRegex = new Regex(
            @"\b(?:has|have|had|are|were|with|make|made|find|found|see|saw)\s+(little)\s+(?:friends|books|apples|students|pencils|pens|toys|questions|mistakes|ideas|photos|chairs|rooms|brothers|sisters|classmates|hobbies|problems|teachers|boys|girls|people|cars|trees)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex TooMuchAdjectiveRegex = new Regex(
            @"\b(too\s+much)\s+(?:expensive|heavy|big|small|fast|slow|hard|difficult|easy|hot|cold|tired|busy|late|early|tall|short|long|far|high|loud|noisy|dark|bright|young|old|weak|strong|rich|poor|sweet|salty)(?=\s+(?:for|to|that|and|but|today|now)\b|\s*[.!?,;:]|$)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex TooMuchPluralCountableRegex = new Regex(
            @"\b(too\s+much)\s+(?:people|students|books|cars|trees|friends|questions|mistakes|problems|things|apples|toys|animals|birds|flowers|children|boys|girls|visitors|customers|passengers)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex ShowOtherOneRegex = new Regex(
            @"\b(?:show|give|pass|bring|hand|buy|get|try)\s+(?:me|him|her|us|them)\s+(other)\s+one\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex NonDurativePerfectForDurationRegex = new Regex(
            @"\b(?:has|have|had)\s+(died|bought|borrowed)\b[^.!?\r\n]{0,55}\bfor\s+(?:a|an|one|two|three|four|five|six|seven|eight|nine|ten|several|many|\d+)\s+(?:hours?|days?|weeks?|months?|years?)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex NotAtHomeHasBeenToRegex = new Regex(
            @"\b(?:isn't|is\s+not|aren't|are\s+not|wasn't|was\s+not)\s+(?:at\s+home|here|in)\b[^.!?\r\n]{0,40}\b(?:has|have|had)\s+(been)\s+to\s+[A-Z][a-zA-Z]+\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex HowLongFutureInDurationRegex = new Regex(
            @"\bHow\s+(long)\s+will\b[^?\r\n]{2,50}\?\s+In\s+(?:a|an|one|two|three|four|five|six|seven|eight|nine|ten|\d+|a\s+few)\s+(?:minutes?|hours?|days?|weeks?|months?|years?)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex SoLittleLivingPluralRegex = new Regex(
            @"\b(so)\s+little\s+(?:children|kids|boys|girls|babies|dogs|cats|puppies|kittens|birds|animals)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex LiedOnSurfaceRegex = new Regex(
            @"\b(lied)\s+on\s+the\s+(?:[a-z]+\s+)?(?:grass|bed|floor|sofa|couch|ground|beach|bench|mat|carpet|sand|meadow)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex SunRaisesRegex = new Regex(
            @"\bthe\s+sun\s+(raises)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex PresentVerbSinceTemporalRegex = new Regex(
            @"\b(I|we|you|they|he|she)\s+(live|lives|work|works|study|studies|know|knows|teach|teaches|learn|learns|stay|stays|keep|keeps|wait|waits)\b(?=[^.!?\r\n]{0,60}\bsince\s+(?:\d{4}|last\s+\w+|yesterday|childhood|my\s+childhood|then|that\s+(?:day|year|time)|Monday|Tuesday|Wednesday|Thursday|Friday|Saturday|Sunday|January|February|March|April|May|June|July|August|September|October|November|December)\b)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Dictionary<string, string> PresentToPastParticiples =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["live"] = "lived", ["lives"] = "lived",
                ["work"] = "worked", ["works"] = "worked",
                ["study"] = "studied", ["studies"] = "studied",
                ["know"] = "known", ["knows"] = "known",
                ["teach"] = "taught", ["teaches"] = "taught",
                ["learn"] = "learned", ["learns"] = "learned",
                ["stay"] = "stayed", ["stays"] = "stayed",
                ["keep"] = "kept", ["keeps"] = "kept",
                ["wait"] = "waited", ["waits"] = "waited"
            };

        private static readonly Regex NotOnlyUninvertedRegex = new Regex(
            @"(?:^|[.!?]\s+)(Not\s+only)\s+(he|she|it|I|you|we|they)\s+([a-zA-Z]+)\b(?=[^.!?\r\n]{1,65}\bbut\b)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex CleftPrepWhereWhenRegex = new Regex(
            @"\b(It\s+(?:is|was)\s+(?:in|on|at|from|by|with)\s+(?:the|my|your|his|her|our|their|a|an|this|that)\s+[a-zA-Z]+(?:\s+[a-zA-Z]+)?)\s+(where|when)\s+(I|you|he|she|it|we|they)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // High-precision K12 exam patterns (zero-false-positive structural rules).
        private static readonly Regex ThereIsNoDoubtWhetherRegex = new Regex(
            @"\bThere\s+(?:is|was)\s+no\s+doubt\s+(whether|if)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex AllOfTheTwoRegex = new Regex(
            @"\b(All)\s+of\s+the\s+(?:two|2)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex TooAdjToVerbRedundantItRegex = new Regex(
            @"\btoo\s+[a-z]+\s+(?:for\s+(?:me|you|him|her|us|them|[a-z]+)\s+)?to\s+(?:carry|lift|move|solve|understand|read|eat|drink|wear|hold|reach|answer|believe|remember|use|fix|repair|finish|open|close)(\s+it)(?=[.!?,;\r\n]|$)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex SoAdjSubjBeThatRegex = new Regex(
            @"(?:^|[.!?]\s+)So\s+([a-z]+)\s+(he|she|it|I|you|we|they)\s+(was|were|is|are)\b(?=[^.!?\r\n]{0,45}\bthat\b)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex NotOnlyButAlsoSingularAreRegex = new Regex(
            @"\bNot\s+only\s+[^.!?\r\n]{2,40}\bbut\s+(?:also\s+)?(?:the|their|his|her|my|our|your|a|an|this|that)\s+(?:teacher|student|boy|girl|man|woman|mother|father|sister|brother|friend|leader|doctor|driver|coach|manager|boss|headmaster|principal)\s+(are|were)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex HaveGoneToTimesRegex = new Regex(
            @"\b(?:has|have)\s+(gone)\s+to\s+[^.!?\r\n]{2,35}\b(?:twice|three\s+times|four\s+times|five\s+times|many\s+times|several\s+times|before)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex ImperativeNegativeTagDoYouRegex = new Regex(
            @"\bDon['’]t\s+[a-z]+[^.!?\r\n]{1,50},\s*(do\s+you)\?",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex ThereIsLittleTagIsntThereRegex = new Regex(
            @"\bThere\s+(?:is|was)\s+(?:little|few)\s+[^.!?\r\n]{1,40},\s*(isn['’]t|wasn['’]t)\s+there\?",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex OneAndAHalfSingularRegex = new Regex(
            @"\bone\s+and\s+a\s+half\s+(hour|day|week|month|year|minute|second|meter|metre|kilometer|kilometre|mile|kilo|kilogram|pound|cup|bottle|glass|apple|book|page|dollar|yuan)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex FeelMyselfAdjectiveRegex = new Regex(
            @"\b(feel|feels|felt)\s+(myself|yourself|yourselves|himself|herself|ourselves|themselves)\s+(?:very\s+|so\s+|quite\s+|really\s+)?(?:satisfied|happy|sad|tired|nervous|excited|proud|lonely|angry|afraid|sick|ill|uncomfortable|comfortable|confident|relaxed|bored|worried|disappointed|pleased|glad|sorry|better|worse|good|bad)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex SpendAGoodTimeRegex = new Regex(
            @"\b(spend|spends|spent)\s+(a\s+(?:good|great|wonderful|nice|lovely|happy|fantastic|pleasant)\s+time)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex ByTheTimePastSimpleRegex = new Regex(
            @"\bBy\s+the\s+time\s+[^,.\r\n]{3,55},\s+(?:the\s+[a-zA-Z]+|I|you|he|she|it|we|they)\s+(already\s+)?(left|went|ate|saw|wrote|arrived|finished|started|began|ended|closed|died|stopped|passed)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Dictionary<string, string> PastSimpleToPerfectParticiples =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["left"] = "left", ["went"] = "gone", ["ate"] = "eaten", ["saw"] = "seen",
                ["wrote"] = "written", ["arrived"] = "arrived", ["finished"] = "finished",
                ["started"] = "started", ["began"] = "begun", ["ended"] = "ended",
                ["closed"] = "closed", ["died"] = "died", ["stopped"] = "stopped", ["passed"] = "passed"
            };

        private static readonly Regex MandativeSubjunctivePrefixRegex = new Regex(
            @"(?:\b(?:suggest|suggests|suggested|insist|insists|insisted|demand|demands|demanded|recommend|recommends|recommended|order|orders|ordered|advise|advises|advised|request|requests|requested|propose|proposes|proposed|require|requires|required|urge|urges|urged|ask|asks|asked)\s+(?:that\s+)?|\bit\s+(?:is|was)\s+(?:important|necessary|essential|vital|urgent|suggested|recommended|requested|required)\s+that\s+)$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // An explicit recommendation for immediate action in the exam register.
        // Avoid factual uses such as "The evidence suggests that he lives here".
        private static readonly Regex UrgentRecommendationRegex = new Regex(
            @"\b(?:I|we)\s+(?:suggest|recommend)\s+that\s+(?:he|she)\s+(goes|comes|studies|reads|writes|speaks|does|starts|stops|leaves|sees|calls|takes)\b(?=[^,;.!?\r\n]{0,55}\b(?:at once|immediately|as soon as possible)\s*(?:[.!?]|$))",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Dictionary<string, string> InformalExamSlangFixes =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["gonna"] = "going to",
                ["wanna"] = "want to",
                ["gotta"] = "have got to",
                ["kinda"] = "kind of",
                ["sorta"] = "sort of",
                ["dunno"] = "don't know"
            };

        private static readonly Dictionary<string, string> SubjectToObjectPronouns =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["I"] = "me", ["he"] = "him", ["she"] = "her", ["we"] = "us", ["they"] = "them"
            };

        private static readonly PhraseRule[] PrepositionPhraseRules =
        {
            new PhraseRule("interested on", "interested in", "介词", "表示“对……感兴趣”应使用 interested in。"),
            new PhraseRule("interested at", "interested in", "介词", "表示“对……感兴趣”应使用 interested in。"),
            new PhraseRule("arrive to", "arrive at", "介词", "表示到达某地点时用 arrive at（小地点）或 arrive in（大地点），不用 arrive to。"),
            new PhraseRule("arrived to", "arrived at", "介词", "表示到达某地点时用 arrived at/in，不用 arrived to。"),
            new PhraseRule("married with", "married to", "介词", "表示“与某人结婚”应使用 be married to。"),
            new PhraseRule("afraid about", "afraid of", "介词", "表示“害怕……”固定搭配为 afraid of。"),
            new PhraseRule("proud about", "proud of", "介词", "表示“为……感到自豪”固定搭配为 proud of。"),
            new PhraseRule("different with", "different from", "介词", "表示“与……不同”常用 different from。"),
            new PhraseRule("depend of", "depend on", "介词", "表示“取决于……”固定搭配为 depend on。"),
            new PhraseRule("by foot", "on foot", "介词", "表示“步行”固定搭配为 on foot，不用 by foot。"),
            new PhraseRule("look the blackboard", "look at the blackboard", "介词", "look 后接看的对象时需要加介词 at。"),
            new PhraseRule("look the picture", "look at the picture", "介词", "look 后接看的对象时需要加介词 at。")
        };

        public Task<GrammarFeedbackResult> ReviewAsync(GrammarFeedbackRequest request,
            CancellationToken cancellationToken)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            cancellationToken.ThrowIfCancellationRequested();
            var stopwatch = Stopwatch.StartNew();
            string text = request.OriginalText ?? string.Empty;
            var corrections = new List<GrammarCorrection>();

            if (text.Trim().Length > 0)
            {
                bool includeHeuristics = _mode == GrammarRuleMode.Full;
                CheckSingularPlural(text, corrections, includeHeuristics);
                CheckK12SyntaxAndCollocations(text, corrections, includeHeuristics);
                CheckTenseAndAgreement(text, corrections, includeHeuristics);
                CheckPrepositions(text, corrections, includeHeuristics);
            }

            IReadOnlyList<GrammarCorrection> valid = GrammarCorrectionValidator.KeepMatchingRanges(text, corrections);
            string corrected = GrammarCorrectionValidator.Apply(text, valid);
            stopwatch.Stop();
            return Task.FromResult(new GrammarFeedbackResult(request, valid, corrected, stopwatch.Elapsed));
        }

        private static void CheckSingularPlural(string text, List<GrammarCorrection> corrections, bool includeHeuristics)
        {
            foreach (Match match in PluralQuantifierRegex.Matches(text))
            {
                string quantifier = match.Groups[1].Value;
                string noun = match.Groups[2].Value;
                if (!CountableNounPlurals.TryGetValue(noun, out string plural)) continue;
                if (!includeHeuristics)
                {
                    if (!PossessionVerbs.Contains(ReadPreviousWord(text, match.Index)) ||
                        !CountedObjectEndingRegex.IsMatch(text, match.Index + match.Length)) continue;
                }
                string nextWord = ReadNextWordInSameClause(text, match.Index + match.Length);
                if (quantifier.Equals("both", StringComparison.OrdinalIgnoreCase) &&
                    nextWord.Equals("and", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (nextWord.Length > 0 && IsLikelyCompoundHeadNoun(nextWord))
                    continue;

                string suggested = quantifier + " " + PreserveCase(noun, plural);
                corrections.Add(new GrammarCorrection(
                    match.Index, match.Length, match.Value, suggested, "单复数",
                    $"数量词「{quantifier}」后面的可数名词「{noun}」需用复数形式 {plural}。"));
            }

            foreach (Match match in IrregularTypoRegex.Matches(text))
            {
                if (IrregularPluralTypos.TryGetValue(match.Value, out string fixedWord))
                {
                    corrections.Add(new GrammarCorrection(
                        match.Index,
                        match.Length,
                        match.Value,
                        PreserveCase(match.Value, fixedWord),
                        "单复数",
                        $"「{match.Value}」是不规则或不可数名词，正确形式为 {fixedWord}。"));
                }
            }

            foreach (Match match in ArticleVowelRegex.Matches(text))
            {
                string nextWord = match.Groups[1].Value;
                string article = match.Value[0] == 'A' ? "An" : "an";
                corrections.Add(new GrammarCorrection(
                    match.Index,
                    match.Length,
                    match.Value,
                    article + " " + nextWord,
                    "冠词",
                    $"「{nextWord}」以元音音素开头，前面的不定冠词应使用 an。"));
            }

            foreach (Match match in ArticleConsonantRegex.Matches(text))
            {
                string art = match.Groups[1].Value;
                string nextWord = match.Groups[2].Value;
                if (nextWord.Length < 2) continue;
                // Skip all-caps acronyms (e.g. "an NBA player", "an MP3", "an FBI agent")
                if (nextWord.Length <= 5 && char.IsUpper(nextWord[0]) && char.IsUpper(nextWord[1]))
                    continue;
                if (SilentHWords.Contains(nextWord)) continue;

                char firstLower = char.ToLowerInvariant(nextWord[0]);
                bool startsWithVowelLetter = firstLower == 'a' || firstLower == 'e' || firstLower == 'i' || firstLower == 'o' || firstLower == 'u';
                bool isConsonantSound = (!startsWithVowelLetter && char.IsLower(nextWord[0])) ||
                                        ConsonantSoundVowelLetterWords.Contains(nextWord);
                if (!isConsonantSound) continue;

                string fixedArt = char.IsUpper(art[0]) ? "A" : "a";
                corrections.Add(new GrammarCorrection(
                    match.Index,
                    match.Length,
                    match.Value,
                    fixedArt + " " + nextWord,
                    "冠词",
                    $"「{nextWord}」以辅音音素开头，前面的不定冠词应使用 a，不用 an。"));
            }
        }

        private static void CheckK12SyntaxAndCollocations(string text, List<GrammarCorrection> corrections, bool includeHeuristics)
        {
            foreach (Match match in StudyLocationRegex.Matches(text))
            {
                if (!includeHeuristics && !match.Groups["time"].Success) continue;
                Group relative = match.Groups[1];
                corrections.Add(new GrammarCorrection(relative.Index, relative.Length, relative.Value,
                    PreserveCase(relative.Value, "where"), "定语从句", "表示学习的地点时，使用 where 或 at which 引导定语从句。"));
            }

            if (includeHeuristics)
            {
                foreach (Match match in BecauseWeatherNounRegex.Matches(text))
                {
                    Group connector = match.Groups[1];
                    corrections.Add(new GrammarCorrection(connector.Index, connector.Length, connector.Value,
                        PreserveInitialCase(connector.Value, "because of"), "介词", "表示原因时，名词短语前用 because of，完整从句前用 because。"));
                }
            }

            corrections.AddRange(EmbeddedQuestionEdits(text));
            foreach (Match m in NegativeFronting.Matches(text))
            {
                Group subject = m.Groups[1], aux = m.Groups[2];
                int length = aux.Index + aux.Length - subject.Index;
                corrections.Add(new GrammarCorrection(subject.Index, length, text.Substring(subject.Index, length),
                    aux.Value + " " + subject.Value, "语序", "否定或半否定副词置于句首时，助动词应提到主语前。"));
            }
            foreach (Match match in IndirectBeInversionRegex.Matches(text))
            {
                int start = match.Groups[1].Index;
                int length = match.Groups[2].Index + match.Groups[2].Length - start;
                string original = text.Substring(start, length);
                corrections.Add(new GrammarCorrection(start, length, original,
                    PreserveCase(original, match.Groups[2].Value + " " + match.Groups[1].Value.ToLowerInvariant()),
                    "语序", "间接问句应使用主语在前、be 动词在后的陈述语序。"));
            }
            // 1. there is + plural quantifier -> there are (guard against uncountable nouns after "some" / "a lot of" / "lots of")
            foreach (Match m in ThereIsPluralRegex.Matches(text))
            {
                string quantifier = m.Groups[3].Value;
                string noun = m.Groups[4].Value;
                if (noun.Equals("lot", StringComparison.OrdinalIgnoreCase)) continue;
                bool ambiguousQuantifier =
                    quantifier.Equals("some", StringComparison.OrdinalIgnoreCase) ||
                    quantifier.StartsWith("a lot", StringComparison.OrdinalIgnoreCase) ||
                    quantifier.StartsWith("lots", StringComparison.OrdinalIgnoreCase);
                bool looksPluralNoun = !CountableNounPlurals.ContainsKey(noun) && !SingularNounsEndingInS.Contains(noun) && (
                    (noun.Length > 2 && noun.EndsWith("s", StringComparison.OrdinalIgnoreCase) &&
                     !noun.Equals("news", StringComparison.OrdinalIgnoreCase) &&
                     !noun.Equals("maths", StringComparison.OrdinalIgnoreCase) &&
                     !noun.Equals("physics", StringComparison.OrdinalIgnoreCase) &&
                     !noun.Equals("grass", StringComparison.OrdinalIgnoreCase)) ||
                    noun.Equals("children", StringComparison.OrdinalIgnoreCase) ||
                    noun.Equals("people", StringComparison.OrdinalIgnoreCase) ||
                    noun.Equals("men", StringComparison.OrdinalIgnoreCase) ||
                    noun.Equals("women", StringComparison.OrdinalIgnoreCase) ||
                    noun.Equals("feet", StringComparison.OrdinalIgnoreCase) ||
                    noun.Equals("teeth", StringComparison.OrdinalIgnoreCase) ||
                    noun.Equals("mice", StringComparison.OrdinalIgnoreCase));
                if (ambiguousQuantifier && !looksPluralNoun) continue;

                int isStart = m.Groups[2].Index;
                corrections.Add(new GrammarCorrection(
                    isStart, m.Groups[2].Length, m.Groups[2].Value, "are",
                    "主谓一致", "there be 句型遵循就近原则，后面是复数名词时应使用 there are。"));
            }

            // 2. there are + a/an singular -> there is
            foreach (Match m in ThereAreSingularRegex.Matches(text))
            {
                if (PluralQuantityRegex.IsMatch(text, m.Groups[4].Index))
                    continue;
                int areStart = m.Groups[2].Index;
                corrections.Add(new GrammarCorrection(
                    areStart, m.Groups[2].Length, m.Groups[2].Value, "is",
                    "主谓一致", "there be 句型后面是单数可数名词（a/an）时应使用 there is。"));
            }

            // 3. modal verb + non-base verb (e.g., can plays / should went)
            foreach (Match m in ModalNonBaseVerbRegex.Matches(text))
            {
                string modal = m.Groups[1].Value;
                string verb = m.Groups[2].Value;
                if (ThirdPersonToBaseVerbs.TryGetValue(verb, out string baseFrom3rd) ||
                    PastToBaseVerbs.TryGetValue(verb, out baseFrom3rd))
                {
                    // Guard against "would liked" vs valid "would like" (already base) and "must have"
                    corrections.Add(new GrammarCorrection(
                        m.Groups[2].Index, m.Groups[2].Length, verb, PreserveCase(verb, baseFrom3rd),
                        "时态", $"情态动词「{modal}」后面必须接动词原形 {baseFrom3rd}。"));
                }
            }

            // 4. want/need/hope + base verb missing "to"
            foreach (Match m in WantMissingToRegex.Matches(text))
            {
                if (ActivityNounPhraseRegex.IsMatch(text, m.Groups[2].Index)) continue;
                string head = m.Groups[1].Value;
                string verb = m.Groups[2].Value;
                corrections.Add(new GrammarCorrection(
                    m.Index, m.Length, m.Value, $"{head} to {verb}",
                    "动词搭配", $"「{head}」后面接动词表示“想要/需要做某事”时，需要加不定式 to（{head} to {verb}）。"));
            }

            // 5. how many + singular countable noun (heuristic: compound noun modifiers like "how many apple orchards")
            if (includeHeuristics)
            {
                foreach (Match m in HowManySingularRegex.Matches(text))
                {
                    string noun = m.Groups[2].Value;
                    string nextWord = ReadNextWordInSameClause(text, m.Index + m.Length);
                    if (nextWord.Length > 0 && IsLikelyCompoundHeadNoun(nextWord)) continue;
                    if (CountableNounPlurals.TryGetValue(noun, out string plural))
                    {
                        corrections.Add(new GrammarCorrection(
                            m.Index, m.Length, m.Value, $"{m.Groups[1].Value} {PreserveCase(noun, plural)}",
                            "单复数", $"how many 用来询问可数名词数量，后面的「{noun}」需用复数 {plural}。"));
                    }
                }
            }

            // 6. Pronoun case: sentence-initial "Me like..." & preposition + subject pronoun ("with he.")
            foreach (Match m in SubjectObjectPronounStartRegex.Matches(text))
            {
                Group meGroup = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    meGroup.Index, meGroup.Length, meGroup.Value, "I",
                    "代词", "在句首作主语时应使用主格 I，不能用宾格 Me。"));
            }
            foreach (Match m in PrepSubjectPronounRegex.Matches(text))
            {
                Group subjGroup = m.Groups[2];
                if (SubjectToObjectPronouns.TryGetValue(subjGroup.Value, out string objPronoun))
                {
                    corrections.Add(new GrammarCorrection(
                        subjGroup.Index, subjGroup.Length, subjGroup.Value, objPronoun,
                        "代词", $"介词「{m.Groups[1].Value}」后面应接人称代词宾格 {objPronoun}。"));
                }
            }

            // 7. Double comparative: "more bigger" -> "bigger"
            foreach (Match m in DoubleComparativeRegex.Matches(text))
            {
                string comp = m.Groups[1].Value;
                corrections.Add(new GrammarCorrection(
                    m.Index, m.Length, m.Value, PreserveCase(m.Value, comp),
                    "比较级", $"「{comp}」本身已经是比较级，前面不需要再加 more。"));
            }

            // 8. Auxiliary do/does agreement (contracted & uncontracted): "he don't" / "She do not likes" / "I doesn't"
            foreach (Match m in ThirdPersonDontRegex.Matches(text))
            {
                string subj = m.Groups[1].Value;
                string aux = m.Groups[2].Value;
                string nextVerb = m.Groups[3].Value;
                bool isUncontracted = aux.IndexOf("not", StringComparison.OrdinalIgnoreCase) >= 0;
                string fixedAux = isUncontracted ? "does not" : "doesn't";
                if (aux.Contains("’")) fixedAux = fixedAux.Replace("'", "’");
                fixedAux = PreserveCase(aux, fixedAux);
                if (!string.IsNullOrEmpty(nextVerb) && ThirdPersonToBaseVerbs.TryGetValue(nextVerb, out string baseVerb))
                {
                    corrections.Add(new GrammarCorrection(
                        m.Index, m.Length, m.Value, $"{subj} {fixedAux} {PreserveCase(nextVerb, baseVerb)}",
                        "主谓一致", $"第三人称单数主语「{subj}」否定用 {fixedAux}，且后面的实义动词要还原为原形 {baseVerb}。"));
                }
                else
                {
                    int auxEnd = m.Groups[2].Index + m.Groups[2].Length;
                    int spanLen = auxEnd - m.Index;
                    corrections.Add(new GrammarCorrection(
                        m.Index, spanLen, text.Substring(m.Index, spanLen), $"{subj} {fixedAux}",
                        "主谓一致", $"第三人称单数主语「{subj}」在一般现在时否定句中应使用 {fixedAux}。"));
                }
            }
            foreach (Match m in PluralDoesntRegex.Matches(text))
            {
                string subj = m.Groups[1].Value;
                string aux = m.Groups[2].Value;
                string nextVerb = m.Groups[3].Value;
                bool isUncontracted = aux.IndexOf("not", StringComparison.OrdinalIgnoreCase) >= 0;
                string fixedAux = isUncontracted ? "do not" : "don't";
                if (aux.Contains("’")) fixedAux = fixedAux.Replace("'", "’");
                fixedAux = PreserveCase(aux, fixedAux);
                if (!string.IsNullOrEmpty(nextVerb) && ThirdPersonToBaseVerbs.TryGetValue(nextVerb, out string baseVerb))
                {
                    corrections.Add(new GrammarCorrection(
                        m.Index, m.Length, m.Value, $"{subj} {fixedAux} {PreserveCase(nextVerb, baseVerb)}",
                        "主谓一致", $"主语「{subj}」否定应用 {fixedAux}，且后面的动词要还原为原形 {baseVerb}。"));
                }
                else
                {
                    int auxEnd = m.Groups[2].Index + m.Groups[2].Length;
                    int spanLen = auxEnd - m.Index;
                    corrections.Add(new GrammarCorrection(
                        m.Index, spanLen, text.Substring(m.Index, spanLen), $"{subj} {fixedAux}",
                        "主谓一致", $"主语「{subj}」在一般现在时否定句中应使用 {fixedAux}，不用 {aux}。"));
                }
            }

            // 9. Chinglish "I very like English" -> "I like English very much"
            foreach (Match m in VeryBeforeVerbRegex.Matches(text))
            {
                string subj = m.Groups[1].Value;
                string verb = m.Groups[2].Value;
                string obj = m.Groups[3].Value.TrimEnd();
                if (obj.Length == 0) continue;
                bool isThirdSing = subj.Equals("he", StringComparison.OrdinalIgnoreCase) ||
                                   subj.Equals("she", StringComparison.OrdinalIgnoreCase) ||
                                   subj.Equals("it", StringComparison.OrdinalIgnoreCase);
                string fixedVerb = verb;
                if (isThirdSing && ThirdPersonSingularVerbs.TryGetValue(verb, out string third))
                    fixedVerb = third;
                else if (!isThirdSing && ThirdPersonToBaseVerbs.TryGetValue(verb, out string baseV))
                    fixedVerb = baseV;
                corrections.Add(new GrammarCorrection(
                    m.Index, m.Length, m.Value, $"{subj} {fixedVerb} {obj} very much",
                    "语序", "副词 very 不能直接修饰实义动词，表示“非常……”应将 very much 放在宾语后面。"));
            }

            // 10. Paired conjunction redundancy: "Although ..., but ..." and "Because ..., so ..."
            foreach (Match m in AlthoughButRegex.Matches(text))
            {
                Group span = m.Groups[1];
                string nextWord = m.Groups[2].Value;
                corrections.Add(new GrammarCorrection(
                    span.Index, span.Length, span.Value, nextWord,
                    "连词", "英语中 although/though 不能与 but 连用，应去掉多余的 but。"));
            }
            foreach (Match m in BecauseSoRegex.Matches(text))
            {
                Group span = m.Groups[1];
                string nextWord = m.Groups[2].Value;
                corrections.Add(new GrammarCorrection(
                    span.Index, span.Length, span.Value, nextWord,
                    "连词", "英语中 because 不能与 so 连用，应去掉多余的 so。"));
            }

            // 11. Missing linking verb 'be' before degree adverb + adjective (heuristic: object-complement verbs like "saw you very happy")
            if (includeHeuristics)
            {
                foreach (Match m in MissingBeBeforeDegreeAdjRegex.Matches(text))
                {
                    if (IsPrecededByAuxiliaryOrTo(text, m.Index)) continue;
                    string subj = m.Groups[1].Value;
                    if ((subj.Equals("it", StringComparison.OrdinalIgnoreCase) ||
                         subj.Equals("you", StringComparison.OrdinalIgnoreCase)) &&
                        IsPrecededByObjectTakingVerb(text, m.Index))
                        continue;
                    string adv = m.Groups[2].Value;
                    string adj = m.Groups[3].Value;
                    string clause = ExtractLocalClause(text, m.Index);
                    bool past = PastMarkerRegex.IsMatch(clause);
                    string beVerb = ResolveBeVerbForSubject(subj, past);
                    corrections.Add(new GrammarCorrection(
                        m.Index, m.Length, m.Value, $"{subj} {beVerb} {adv} {adj}",
                        "动词用法", $"英文中形容词「{adj}」不能直接跟在主语后作谓语，中间需加上系动词 {beVerb}。"));
                }
            }

            // 12. Age with have/has: "He has 10 years old." -> "He is 10 years old."
            foreach (Match m in HaveYearsOldRegex.Matches(text))
            {
                string subj = m.Groups[1].Value;
                string haveVerb = m.Groups[2].Value;
                string ageNum = m.Groups[3].Value;
                string yearsOld = m.Groups[4].Value;
                bool past = haveVerb.Equals("had", StringComparison.OrdinalIgnoreCase);
                string beVerb = ResolveBeVerbForSubject(subj, past);
                corrections.Add(new GrammarCorrection(
                    m.Index, m.Length, m.Value, $"{subj} {beVerb} {ageNum} {yearsOld}",
                    "动词用法", $"英文表达年龄要用 be 动词（{beVerb}），不能直译为 {haveVerb}。"));
            }

            // 13. Direct Wh-question missing subject-auxiliary inversion: "Where you are going?" -> "Where are you going?"
            foreach (Match m in DirectWhUninvertedRegex.Matches(text))
            {
                Group whGroup = m.Groups[1];
                string wh = whGroup.Value;
                string subj = m.Groups[2].Value;
                string aux = m.Groups[3].Value;
                int spanStart = whGroup.Index;
                int spanLen = (m.Index + m.Length) - spanStart;
                string normSubj = subj.Equals("I", StringComparison.OrdinalIgnoreCase) ? "I" : subj.ToLowerInvariant();
                corrections.Add(new GrammarCorrection(
                    spanStart, spanLen, text.Substring(spanStart, spanLen), $"{wh} {aux.ToLowerInvariant()} {normSubj}",
                    "语序", $"特殊疑问句中需将「{aux.ToLowerInvariant()}」提到主语「{normSubj}」前面。"));
            }

            // 14. Verbs requiring gerund (-ing) instead of infinitive (to + verb): "I enjoy to read" -> "I enjoy reading"
            foreach (Match m in GerundAfterVerbRegex.Matches(text))
            {
                string headVerb = m.Groups[1].Value;
                string baseVerb = m.Groups[2].Value;
                if (ProgressiveIngVerbs.TryGetValue(baseVerb, out string ingVerb))
                {
                    corrections.Add(new GrammarCorrection(
                        m.Index, m.Length, m.Value, $"{headVerb} {ingVerb}",
                        "动词搭配", $"「{headVerb}」后面接动词作宾语时需用动名词形式 {ingVerb}，不能接 to {baseVerb}。"));
                }
            }

            // 15. Irregular comparative/superlative typos: "gooder" -> "better", "badder" -> "worse"
            foreach (Match m in IrregularComparativeTypoRegex.Matches(text))
            {
                if (IrregularComparativeFixes.TryGetValue(m.Value, out string fixedForm))
                {
                    corrections.Add(new GrammarCorrection(
                        m.Index, m.Length, m.Value, PreserveCase(m.Value, fixedForm),
                        "比较级", $"「{m.Value}」是不规则形容词/副词的误拼，正确形式应为 {fixedForm}。"));
                }
            }

            // 16. Zero-ambiguity Chinglish: "my speaking English" -> "my spoken English", "my writing English" -> "my written English"
            foreach (Match m in PossessiveSpeakingEnglishRegex.Matches(text))
            {
                string nextWord = ReadNextWordInSameClause(text, m.Index + m.Length);
                // A possessive gerund can be a subject of an action/causative verb or take its own object, as in
                // "My speaking English helps her", "I appreciate his speaking English", and "her writing English poems".
                if (IsValidPossessiveSpeakingEnglishGerund(text, m, nextWord))
                    continue;
                string poss = m.Groups[1].Value;
                string gerund = m.Groups[2].Value;
                string lang = m.Groups[3].Value;
                string participle = gerund.Equals("writing", StringComparison.OrdinalIgnoreCase) ? "written" : "spoken";
                string labelZh = gerund.Equals("writing", StringComparison.OrdinalIgnoreCase) ? "书面英语" : "英语口语";
                corrections.Add(new GrammarCorrection(
                    m.Index, m.Length, m.Value, $"{poss} {participle} {lang}",
                    "搭配", $"表示“{labelZh}”作名词短语时应用过去分词 {participle}（{poss} {participle} {lang}）。"));
            }

            // 17. Exam-penalized informal slang contractions: wanna/gonna/gotta/kinda/sorta/dunno
            foreach (Match m in InformalExamSlangRegex.Matches(text))
            {
                if (InformalExamSlangFixes.TryGetValue(m.Value, out string formal))
                {
                    corrections.Add(new GrammarCorrection(
                        m.Index, m.Length, m.Value, PreserveInitialCase(m.Value, formal),
                        "规范表达", $"「{m.Value}」为非正式口语缩略，中高考与规范英语应使用「{formal}」。"));
                }
            }

            // 18. High-precision Middle/High School (中高考) exam syntax rules (zero-ambiguity)
            foreach (Match match in UrgentRecommendationRegex.Matches(text))
            {
                Group verb = match.Groups[1];
                string baseVerb = ThirdPersonToBaseVerbs.TryGetValue(verb.Value, out string known)
                    ? known : verb.Value.Substring(0, verb.Length - 1);
                corrections.Add(new GrammarCorrection(verb.Index, verb.Length, verb.Value,
                    PreserveCase(verb.Value, baseVerb), "虚拟语气", "表示采取行动的建议时，考试英语中 that 从句用动词原形或 should 加动词原形。"));
            }

            foreach (Match m in ThereHavePluralRegex.Matches(text))
            {
                corrections.Add(new GrammarCorrection(
                    m.Groups[2].Index, m.Groups[2].Length, m.Groups[2].Value,
                    PreserveCase(m.Groups[2].Value, "are"),
                    "存在句", "表示“某处有……”应使用 There be 句型，复数主语用 There are，不能用 There have。"));
            }

            foreach (Match m in HumanBeUsedToBaseRegex.Matches(text))
            {
                string verb = m.Groups[3].Value;
                if (ProgressiveIngVerbs.TryGetValue(verb, out string ingForm))
                {
                    corrections.Add(new GrammarCorrection(
                        m.Groups[3].Index, verb.Length, verb, PreserveCase(verb, ingForm),
                        "非谓语动词", $"be used to 表示“习惯于”，to 是介词，后面应接动名词 {ingForm}。"));
                }
            }

            foreach (Match m in UncountableIndefiniteArticleRegex.Matches(text))
            {
                string nextWord = ReadNextWordInSameClause(text, m.Index + m.Length);
                if (UncountableCompoundHeadBlockers.Contains(nextWord) || IsLikelyCompoundHeadNoun(nextWord))
                    continue;
                string noun = m.Groups[3].Value;
                string adjPart = m.Groups[2].Value;
                string replacement = string.IsNullOrEmpty(adjPart) ? noun : adjPart + noun;
                corrections.Add(new GrammarCorrection(
                    m.Index, m.Length, m.Value, PreserveInitialCase(m.Value, replacement),
                    "不可数名词", $"「{noun}」是不可数名词，前面不能直接加不定冠词 a/an。"));
            }

            foreach (Match m in OpenCloseApplianceRegex.Matches(text))
            {
                string verb = m.Groups[1].Value;
                string fixedVerb = verb.Equals("open", StringComparison.OrdinalIgnoreCase) ? "turn on" : "turn off";
                corrections.Add(new GrammarCorrection(
                    m.Groups[1].Index, verb.Length, verb, PreserveInitialCase(verb, fixedVerb),
                    "搭配", $"表示打开/关闭电器或灯光应用 {fixedVerb}，不用 {verb.ToLowerInvariant()}。"));
            }

            foreach (Match m in OneOfPluralAreRegex.Matches(text))
            {
                string beVerb = m.Groups[2].Value;
                string expected = beVerb.Equals("were", StringComparison.OrdinalIgnoreCase) ? "was" : "is";
                corrections.Add(new GrammarCorrection(
                    m.Groups[2].Index, beVerb.Length, beVerb, PreserveCase(beVerb, expected),
                    "主谓一致", $"「One of + 复数名词」作主语时，中心词是 One（单数），谓语动词应用 {expected}。"));
            }

            foreach (Match m in IfIAmWouldRegex.Matches(text))
            {
                corrections.Add(new GrammarCorrection(
                    m.Groups[2].Index, m.Groups[2].Length, m.Groups[2].Value,
                    PreserveCase(m.Groups[2].Value, "were"),
                    "虚拟语气", "与现在事实相反的虚拟条件句中，be 动词统一使用 were（If I were ...）。"));
            }

            foreach (Match m in HowAnExclamationRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveInitialCase(g.Value, "What"),
                    "感叹句", "感叹句修饰“a/an + 形容词 + 单数可数名词”时应使用 What，不用 How。"));
            }

            foreach (Match m in SeeingFromVantageRegex.Matches(text))
            {
                Group seeingGroup = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    seeingGroup.Index, seeingGroup.Length, seeingGroup.Value,
                    PreserveInitialCase(seeingGroup.Value, "Seen"),
                    "非谓语动词", "从某处“被看”表被动关系，作状语时应用过去分词 Seen from ...。"));
            }

            foreach (Match m in PresentVerbSinceTemporalRegex.Matches(text))
            {
                string subj = m.Groups[1].Value;
                string verb = m.Groups[2].Value;
                if (IsPrecededByAuxiliaryOrTo(text, m.Index) ||
                    !IsStandalonePronounSubject(text, m.Index, subj, allowCoordinatedPlural: false))
                    continue;
                if (PresentToPastParticiples.TryGetValue(verb, out string participle))
                {
                    string aux = (subj.Equals("he", StringComparison.OrdinalIgnoreCase) ||
                                  subj.Equals("she", StringComparison.OrdinalIgnoreCase)) ? "has" : "have";
                    corrections.Add(new GrammarCorrection(
                        m.Groups[2].Index, verb.Length, verb, $"{aux} {participle}",
                        "现在完成时", $"句中含时间状语 since 表示动作从过去持续到现在，应用现在完成时 {aux} {participle}。"));
                }
            }

            foreach (Match m in NotOnlyUninvertedRegex.Matches(text))
            {
                string notOnly = m.Groups[1].Value;
                string subj = m.Groups[2].Value;
                string verb = m.Groups[3].Value;
                string aux = null;
                string baseVerb = null;
                bool isThirdSing = subj.Equals("he", StringComparison.OrdinalIgnoreCase) ||
                                   subj.Equals("she", StringComparison.OrdinalIgnoreCase) ||
                                   subj.Equals("it", StringComparison.OrdinalIgnoreCase);
                if (isThirdSing && ThirdPersonToBaseVerbs.TryGetValue(verb, out baseVerb))
                    aux = "does";
                else if (!isThirdSing && ThirdPersonSingularVerbs.ContainsKey(verb))
                {
                    aux = "do";
                    baseVerb = verb.ToLowerInvariant();
                }
                else if (PastToBaseVerbs.TryGetValue(verb, out baseVerb))
                    aux = "did";

                if (aux != null && baseVerb != null)
                {
                    int spanStart = m.Groups[1].Index;
                    int spanEnd = m.Groups[3].Index + m.Groups[3].Length;
                    string original = text.Substring(spanStart, spanEnd - spanStart);
                    string suggestion = $"{notOnly} {aux} {subj} {baseVerb}";
                    corrections.Add(new GrammarCorrection(
                        spanStart, spanEnd - spanStart, original, suggestion,
                        "倒装句", $"Not only 位于句首时，前分句须使用部分倒装：{suggestion}。"));
                }
            }

            foreach (Match m in CleftPrepWhereWhenRegex.Matches(text))
            {
                Group rel = m.Groups[2];
                corrections.Add(new GrammarCorrection(
                    rel.Index, rel.Length, rel.Value, PreserveCase(rel.Value, "that"),
                    "强调句", "强调句型「It is/was + 介词短语 + that ...」中应使用 that，不能用 where/when。"));
            }

            foreach (Match m in ByTheTimePastSimpleRegex.Matches(text))
            {
                string alreadyPart = m.Groups[1].Value;
                Group verbGroup = m.Groups[2];
                if (PastSimpleToPerfectParticiples.TryGetValue(verbGroup.Value, out string participle))
                {
                    int spanStart = m.Groups[1].Success ? m.Groups[1].Index : verbGroup.Index;
                    int spanEnd = verbGroup.Index + verbGroup.Length;
                    string original = text.Substring(spanStart, spanEnd - spanStart);
                    string suggestion = $"had {alreadyPart}{participle}";
                    corrections.Add(new GrammarCorrection(
                        spanStart, spanEnd - spanStart, original, suggestion,
                        "过去完成时", $"By the time 引导过去时间状语从句时，主句表示“过去的过去”，应用过去完成时 {suggestion}。"));
                }
            }

            foreach (Match m in ComparingWithParticipleRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveInitialCase(g.Value, "Compared"),
                    "非谓语动词", "表示“与……相比”表被动关系，作状语时应用过去分词 Compared with/to。"));
            }

            foreach (Match m in NonRestrictiveThatRegex.Matches(text))
            {
                string head = m.Groups[1].Value;
                if (NonRestrictiveTransitionBlockers.Contains(head)) continue;
                Group rel = m.Groups[2];
                bool isPerson = head.IndexOf(' ') >= 0 &&
                    Regex.IsMatch(head, @"\b(?:father|mother|sister|brother|teacher|friend|uncle|aunt|grandmother|grandfather|boss|neighbor|coach)$", RegexOptions.IgnoreCase);
                string replacement = isPerson ? "who" : "which";
                corrections.Add(new GrammarCorrection(
                    rel.Index, rel.Length, rel.Value, PreserveCase(rel.Value, replacement),
                    "定语从句", $"非限制性定语从句（逗号后）不能用 that，此处应改为 {replacement}。"));
            }

            foreach (Match m in ItIsHighTimePresentRegex.Matches(text))
            {
                Group verb = m.Groups[1];
                if (HighTimeVerbToPast.TryGetValue(verb.Value, out string pastForm))
                {
                    corrections.Add(new GrammarCorrection(
                        verb.Index, verb.Length, verb.Value, PreserveCase(verb.Value, pastForm),
                        "虚拟语气", $"It is high/about time (that) 句型要求虚拟语气，从句动词应用一般过去时 {pastForm}（或 should + 原形）。"));
                }
            }

            foreach (Match m in OnlyClauseUninvertedRegex.Matches(text))
            {
                Group subj = m.Groups[1], verb = m.Groups[2];
                if (OnlyInversionPastToBase.TryGetValue(verb.Value, out string baseVerb))
                {
                    int spanStart = subj.Index;
                    int spanEnd = verb.Index + verb.Length;
                    string original = text.Substring(spanStart, spanEnd - spanStart);
                    string suggestion = $"did {subj.Value} {baseVerb}";
                    corrections.Add(new GrammarCorrection(
                        spanStart, spanEnd - spanStart, original, suggestion,
                        "倒装句", $"Only + 状语置于句首时，主句须部分倒装，改为「{suggestion}」。"));
                }
            }

            foreach (Match m in CorrelativePronounBeRegex.Matches(text))
            {
                string subj = m.Groups[1].Value;
                Group be = m.Groups[2];
                string expected = ResolveBeVerbForSubject(subj, past: false);
                if (!be.Value.Equals(expected, StringComparison.OrdinalIgnoreCase))
                {
                    corrections.Add(new GrammarCorrection(
                        be.Index, be.Length, be.Value, PreserveCase(be.Value, expected),
                        "主谓一致", $"neither...nor... / either...or... 遵循就近原则，靠近谓语的主语为「{subj}」，be 动词应用 {expected}。"));
                }
            }

            foreach (Match m in PastCounterfactualRegex.Matches(text))
            {
                Group verb = m.Groups[2];
                if (CounterfactualBaseToParticiple.TryGetValue(verb.Value, out string pp))
                {
                    string suggestion = "have " + pp;
                    corrections.Add(new GrammarCorrection(
                        verb.Index, verb.Length, verb.Value, suggestion,
                        "虚拟语气", $"与过去事实相反的虚拟条件句，主句应用 {m.Groups[1].Value.ToLowerInvariant()} have + 过去分词（{suggestion}）。"));
                }
            }

            foreach (Match m in InOrderToNotRegex.Matches(text))
            {
                Group g = m.Groups[2];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, "not to",
                    "语序", "不定式的否定形式应将 not 置于 to 前，写作 in order not to。"));
            }

            foreach (Match m in SuchManyMuchRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveCase(g.Value, "so"),
                    "搭配", "many/much/few/little 表示数量时前面须用 so，不能用 such。"));
            }

            foreach (Match m in NoUseGoodToVerbRegex.Matches(text))
            {
                Group span = m.Groups[1], verb = m.Groups[2];
                string ing = ProgressiveIngVerbs.TryGetValue(verb.Value, out string known)
                    ? known
                    : (verb.Value.EndsWith("e", StringComparison.OrdinalIgnoreCase) && !verb.Value.EndsWith("ee", StringComparison.OrdinalIgnoreCase)
                        ? verb.Value.Substring(0, verb.Value.Length - 1) + "ing"
                        : verb.Value + "ing");
                corrections.Add(new GrammarCorrection(
                    span.Index, span.Length, span.Value, ing,
                    "非谓语动词", $"固定句型 It is no use/good doing sth. 后面应接动名词 {ing}。"));
            }

            foreach (Match m in DependsOnIfRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveCase(g.Value, "whether"),
                    "宾语从句", "介词后面引导表示“是否”的宾语从句应使用 whether，不能用 if。"));
            }

            foreach (Match m in MarryWithRegex.Matches(text))
            {
                string verbOnly = m.Groups[1].Value.Split(' ')[0];
                corrections.Add(new GrammarCorrection(
                    m.Groups[1].Index, m.Groups[1].Length, m.Groups[1].Value, verbOnly,
                    "搭配", "marry 为及物动词，表示“与某人结婚”直接用 marry sb.，不加 with。"));
            }

            foreach (Match m in ReturnBackRegex.Matches(text))
            {
                string verbOnly = m.Groups[1].Value.Split(' ')[0];
                corrections.Add(new GrammarCorrection(
                    m.Groups[1].Index, m.Groups[1].Length, m.Groups[1].Value, verbOnly,
                    "搭配", "return 本身已含“归还/返回”之意，不与 back 连用。"));
            }

            foreach (Match m in EnterIntoPhysicalRegex.Matches(text))
            {
                string verbOnly = m.Groups[1].Value.Split(' ')[0];
                corrections.Add(new GrammarCorrection(
                    m.Groups[1].Index, m.Groups[1].Length, m.Groups[1].Value, verbOnly,
                    "搭配", "enter 表示进入具体场所时是及物动词，直接接地点名词，不加 into。"));
            }

            foreach (Match m in GivingMoreTimeRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveInitialCase(g.Value, "Given"),
                    "非谓语动词", "表示“如果被给予更多时间/帮助”表被动关系，应用过去分词 Given。"));
            }

            foreach (Match m in LosingInThoughtRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveInitialCase(g.Value, "Lost"),
                    "非谓语动词", "be lost in thought 为固定搭配，作状语时用过去分词 Lost。"));
            }

            foreach (Match m in SuperlativeWhatRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveCase(g.Value, "that"),
                    "定语从句", "先行词受最高级修饰时，定语从句引导词应用 that，不能用 what。"));
            }

            foreach (Match m in MissingTheSuperlativeNounRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, "the " + g.Value,
                    "冠词", "形容词最高级修饰名词作表语时，前面通常须加定冠词 the。"));
            }

            foreach (Match m in LittleUninvertedRegex.Matches(text))
            {
                Group subj = m.Groups[1], verb = m.Groups[2];
                if (LittlePastToBase.TryGetValue(verb.Value, out string baseVerb))
                {
                    int start = subj.Index, len = verb.Index + verb.Length - start;
                    string sug = $"did {subj.Value} {baseVerb}";
                    corrections.Add(new GrammarCorrection(
                        start, len, text.Substring(start, len), sug,
                        "倒装句", $"否定意义的副词 Little 置于句首时，主句须部分倒装，改为「{sug}」。"));
                }
            }

            foreach (Match m in CleftTimeWhenRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveCase(g.Value, "that"),
                    "强调句", "强调句型「It was + 时间状语 + that ...」中应使用 that，不能用 when。"));
            }

            foreach (Match m in DurationPluralAreARegex.Matches(text))
            {
                Group be = m.Groups[1];
                string expected = be.Value.Equals("were", StringComparison.OrdinalIgnoreCase) ? "was" : "is";
                corrections.Add(new GrammarCorrection(
                    be.Index, be.Length, be.Value, PreserveCase(be.Value, expected),
                    "主谓一致", $"表示时间、金钱、距离等复数名词作整体主语时，谓语动词用单数 {expected}。"));
            }

            foreach (Match m in AsWellAsAgreementRegex.Matches(text))
            {
                Group be = m.Groups[1];
                string expected = be.Value.Equals("were", StringComparison.OrdinalIgnoreCase) ? "was" : "is";
                corrections.Add(new GrammarCorrection(
                    be.Index, be.Length, be.Value, PreserveCase(be.Value, expected),
                    "主谓一致", $"A as well as / together with B 作主语时，谓语动词与前面的主语 A 保持一致，应用 {expected}。"));
            }

            foreach (Match m in HaveObjBaseVerbRegex.Matches(text))
            {
                Group verb = m.Groups[1];
                if (RegularRepairParticiples.TryGetValue(verb.Value, out string pp))
                {
                    corrections.Add(new GrammarCorrection(
                        verb.Index, verb.Length, verb.Value, PreserveCase(verb.Value, pp),
                        "非谓语动词", $"have/get sth. done 表示“请人做某事”，宾补应用过去分词 {pp}。"));
                }
            }

            foreach (Match m in InanimateModalActiveRegex.Matches(text))
            {
                Group verb = m.Groups[1];
                string key = Regex.Replace(verb.Value, @"\s+", " ");
                if (RegularRepairParticiples.TryGetValue(key, out string pp))
                {
                    corrections.Add(new GrammarCorrection(
                        verb.Index, verb.Length, verb.Value, "be " + pp,
                        "被动语态", $"无生命主语与动作构成被动关系，情态动词后应用被动语态 be {pp}。"));
                }
            }

            foreach (Match m in WithObjActiveParticipleRegex.Matches(text))
            {
                Group part = m.Groups[1];
                if (IngToPassiveParticiple.TryGetValue(part.Value, out string pp))
                {
                    corrections.Add(new GrammarCorrection(
                        part.Index, part.Length, part.Value, PreserveCase(part.Value, pp),
                        "非谓语动词", $"with 复合结构中宾语与动作呈被动完成关系，应用过去分词 {pp}。"));
                }
            }

            foreach (Match m in TwoOneAndAnotherRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveCase(g.Value, "the other"),
                    "代词", "表示两者中的“一个……另一个……”固定搭配为 one ... and the other ...。"));
            }

            foreach (Match m in WouldRatherBaseRegex.Matches(text))
            {
                Group verb = m.Groups[1];
                if (WouldRatherBaseToPast.TryGetValue(verb.Value, out string pastForm))
                {
                    corrections.Add(new GrammarCorrection(
                        verb.Index, verb.Length, verb.Value, PreserveCase(verb.Value, pastForm),
                        "虚拟语气", $"would rather 后接从句表示希望现在或将来发生的事时，从句谓语用一般过去时 {pastForm}。"));
                }
            }

            foreach (Match m in AndSoUninvertedRegex.Matches(text))
            {
                string firstSubj = m.Groups[1].Value;
                Group span = m.Groups[2], subj = m.Groups[3], aux = m.Groups[4];
                if (firstSubj.Equals(subj.Value, StringComparison.OrdinalIgnoreCase)) continue;
                string sug = $"so {aux.Value} {subj.Value}";
                corrections.Add(new GrammarCorrection(
                    span.Index, span.Length, span.Value, sug,
                    "倒装句", $"表示“另一主语也一样”时须使用部分倒装「{sug}」。"));
            }

            foreach (Match m in TheDayWhichMetRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveCase(g.Value, "when"),
                    "定语从句", "先行词表示时间且从句中缺少时间状语时，应用关系副词 when（或 on/in which）。"));
            }

            foreach (Match m in ReasonBecauseRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveCase(g.Value, "why"),
                    "定语从句", "表示“……的原因”固定搭配为 the reason why ...，不与 because 连用。"));
            }

            foreach (Match m in SentenceInitialIfOrNotRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveInitialCase(g.Value, "Whether"),
                    "主语从句", "位于句首引导主语从句且含 or not 时，必须使用 Whether，不能用 If。"));
            }

            foreach (Match m in FindThatAdjToRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveCase(g.Value, "it"),
                    "形式宾语", "find/make/think + it + adj. + to do 中须用 it 作形式宾语，不能用 that。"));
            }

            foreach (Match m in ReportedSpeechWillNextDayRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveCase(g.Value, "would"),
                    "时态", "主句为一般过去时的间接引语中，从句表示过去将来应用 would，不用 will。"));
            }

            foreach (Match m in IrregularPossessiveTypoRegex.Matches(text))
            {
                if (IrregularPossessiveFixes.TryGetValue(m.Groups[1].Value, out string fixedForm))
                {
                    corrections.Add(new GrammarCorrection(
                        m.Index, m.Length, m.Value, PreserveInitialCase(m.Value, fixedForm),
                        "名词所有格", $"不规则复数名词不以 s 结尾，所有格直接加 's，应写作 {fixedForm}。"));
                }
            }

            foreach (Match m in EnjoyObjectPronounRegex.Matches(text))
            {
                string subj = m.Groups[1].Value;
                Group obj = m.Groups[2];
                string expectedReflexive = null;
                if (subj.Equals("I", StringComparison.OrdinalIgnoreCase) && obj.Value.Equals("me", StringComparison.OrdinalIgnoreCase)) expectedReflexive = "myself";
                else if (subj.Equals("we", StringComparison.OrdinalIgnoreCase) && obj.Value.Equals("us", StringComparison.OrdinalIgnoreCase)) expectedReflexive = "ourselves";
                else if (subj.Equals("you", StringComparison.OrdinalIgnoreCase) && obj.Value.Equals("you", StringComparison.OrdinalIgnoreCase)) expectedReflexive = "yourself";
                else if (subj.Equals("they", StringComparison.OrdinalIgnoreCase) && obj.Value.Equals("them", StringComparison.OrdinalIgnoreCase)) expectedReflexive = "themselves";
                else if (subj.Equals("he", StringComparison.OrdinalIgnoreCase) && obj.Value.Equals("him", StringComparison.OrdinalIgnoreCase)) expectedReflexive = "himself";
                else if (subj.Equals("she", StringComparison.OrdinalIgnoreCase) && obj.Value.Equals("her", StringComparison.OrdinalIgnoreCase)) expectedReflexive = "herself";
                if (expectedReflexive != null)
                {
                    corrections.Add(new GrammarCorrection(
                        obj.Index, obj.Length, obj.Value, PreserveCase(obj.Value, expectedReflexive),
                        "反身代词", $"表示“玩得开心”固定搭配为 enjoy oneself，此处应用反身代词 {expectedReflexive}。"));
                }
            }

            foreach (Match m in HelpYouToFoodRegex.Matches(text))
            {
                Group obj = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    obj.Index, obj.Length, obj.Value, PreserveCase(obj.Value, "yourself"),
                    "反身代词", "表示“请随便吃/喝……”固定搭配为 Help yourself/yourselves to ...。"));
            }

            foreach (Match m in CardinalFloorOrdinalRegex.Matches(text))
            {
                Group num = m.Groups[1];
                if (SmallCardinalsToOrdinals.TryGetValue(num.Value, out string ordinal))
                {
                    corrections.Add(new GrammarCorrection(
                        num.Index, num.Length, num.Value, PreserveCase(num.Value, ordinal),
                        "数词", $"表示“第几层/第几个”须用序数词 {ordinal}，不能用基数词 {num.Value}。"));
                }
            }

            foreach (Match m in BuyForIndirectObjectRegex.Matches(text))
            {
                Group prep = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    prep.Index, prep.Length, prep.Value, PreserveCase(prep.Value, "for"),
                    "介词", "buy/cook/order 等动词的双宾语转换应搭配介词 for，不能用 to。"));
            }

            foreach (Match m in NoBeImperativeRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveInitialCase(g.Value, "Don't"),
                    "祈使句", "否定祈使句须用 Don't + 动词原形（如 Don't be late），不能用 No/Not be。"));
            }

            foreach (Match m in ImperativeAndNegativeOutcomeRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveCase(g.Value, "or"),
                    "连词", "「祈使句 + or + 陈述句」表示“否则就会……”，此处应用 or，不用 and。"));
            }

            foreach (Match m in SemiNegativeTagQuestionRegex.Matches(text))
            {
                Group aux = m.Groups[1];
                if (NegativeTagToPositiveAux.TryGetValue(aux.Value, out string positiveAux))
                {
                    corrections.Add(new GrammarCorrection(
                        aux.Index, aux.Length, aux.Value, PreserveCase(aux.Value, positiveAux),
                        "反意疑问句", $"前句含半否定词，反意疑问部分应遵循“前否后肯”，改为 {positiveAux}。"));
                }
            }

            foreach (Match m in LetsTagQuestionRegex.Matches(text))
            {
                Group tag = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    tag.Index, tag.Length, tag.Value, PreserveCase(tag.Value, "shall we"),
                    "反意疑问句", "Let's 开头的祈使句，反意疑问部分固定用 shall we?。"));
            }

            foreach (Match m in ThereIsNoDoubtWhetherRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveCase(g.Value, "that"),
                    "同位语从句", "There is no doubt 后接同位语从句表示肯定无疑时，固定用 that，不用 whether/if。"));
            }

            foreach (Match m in AllOfTheTwoRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveInitialCase(g.Value, "Both"),
                    "代词", "表示两者“都”应用 Both，all 用于三者及以上。"));
            }

            foreach (Match m in TooAdjToVerbRedundantItRegex.Matches(text))
            {
                Group itGroup = m.Groups[1];
                // Anchor to preceding verb token so original/suggested fragments are non-empty.
                int verbEnd = itGroup.Index;
                int verbStart = verbEnd - 1;
                while (verbStart > 0 && char.IsLetter(text[verbStart - 1])) verbStart--;
                string verb = text.Substring(verbStart, verbEnd - verbStart);
                string orig = text.Substring(verbStart, (itGroup.Index + itGroup.Length) - verbStart);
                corrections.Add(new GrammarCorrection(
                    verbStart, orig.Length, orig, verb,
                    "固定句型", "too ... to do 结构中，主语已充当不定式的逻辑宾语，句末不再重复加 it。"));
            }

            foreach (Match m in SoAdjSubjBeThatRegex.Matches(text))
            {
                Group subj = m.Groups[2], be = m.Groups[3];
                int start = subj.Index;
                int len = (be.Index + be.Length) - start;
                string sug = $"{be.Value} {subj.Value}";
                corrections.Add(new GrammarCorrection(
                    start, len, text.Substring(start, len), sug,
                    "倒装句", $"「So + 形容词/副词」位于句首时，主句须部分倒装，改为「{sug}」。"));
            }

            foreach (Match m in NotOnlyButAlsoSingularAreRegex.Matches(text))
            {
                Group be = m.Groups[1];
                string expected = be.Value.Equals("were", StringComparison.OrdinalIgnoreCase) ? "was" : "is";
                corrections.Add(new GrammarCorrection(
                    be.Index, be.Length, be.Value, PreserveCase(be.Value, expected),
                    "主谓一致", $"not only ... but also ... 连接主语时遵循就近原则，此处与单数主语保持一致应用 {expected}。"));
            }

            foreach (Match m in HaveGoneToTimesRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveCase(g.Value, "been"),
                    "现在完成时", "表示“曾去过某地（几次）”应用 have/has been to，have/has gone to 表示去了未归。"));
            }

            foreach (Match m in ImperativeNegativeTagDoYouRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveCase(g.Value, "will you"),
                    "反意疑问句", "否定祈使句 Don't ... 的反意疑问部分固定使用 will you?。"));
            }

            foreach (Match m in ThereIsLittleTagIsntThereRegex.Matches(text))
            {
                Group g = m.Groups[1];
                string pos = g.Value.StartsWith("was", StringComparison.OrdinalIgnoreCase) ? "was" : "is";
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveCase(g.Value, pos),
                    "反意疑问句", $"前句含半否定词 little/few，反意疑问部分须“前否后肯”，改为 {pos} there?。"));
            }

            foreach (Match m in OneAndAHalfSingularRegex.Matches(text))
            {
                Group noun = m.Groups[1];
                string plural = noun.Value.EndsWith("s", StringComparison.OrdinalIgnoreCase)
                    ? noun.Value + "es"
                    : noun.Value + "s";
                if (noun.Value.Equals("yuan", StringComparison.OrdinalIgnoreCase)) continue;
                corrections.Add(new GrammarCorrection(
                    noun.Index, noun.Length, noun.Value, plural,
                    "单复数", $"one and a half 表示数量大于 1，后面可数名词须用复数形式 {plural}。"));
            }

            foreach (Match m in FeelMyselfAdjectiveRegex.Matches(text))
            {
                Group verb = m.Groups[1], refl = m.Groups[2];
                int start = verb.Index;
                int len = (refl.Index + refl.Length) - start;
                corrections.Add(new GrammarCorrection(
                    start, len, text.Substring(start, len), verb.Value,
                    "搭配", "feel 作系动词接形容词表示感受时，直接用 feel + 形容词，不加反身代词。"));
            }

            foreach (Match m in SpendAGoodTimeRegex.Matches(text))
            {
                Group verb = m.Groups[1];
                string repl = verb.Value.Equals("spent", StringComparison.OrdinalIgnoreCase) ? "had"
                    : (verb.Value.Equals("spends", StringComparison.OrdinalIgnoreCase) ? "has" : "have");
                corrections.Add(new GrammarCorrection(
                    verb.Index, verb.Length, verb.Value, PreserveCase(verb.Value, repl),
                    "搭配", $"表示“玩得开心/度过愉快时光”固定搭配为 {repl} a good/great time，不用 {verb.Value}。"));
            }

            foreach (Match m in InanimatePastPerfectActiveRegex.Matches(text))
            {
                Group had = m.Groups[1];
                Group verb = m.Groups[2];
                int start = had.Index;
                int len = (verb.Index + verb.Length) - start;
                string orig = text.Substring(start, len);
                string sug = $"{had.Value}been {verb.Value}";
                corrections.Add(new GrammarCorrection(
                    start, len, orig, sug,
                    "被动语态", $"主语与动作构成被动关系，过去完成时被动语态应用「{sug}」。"));
            }

            foreach (Match m in CompletedObjParticipleRegex.Matches(text))
            {
                Group verb = m.Groups[1];
                string lower = verb.Value.ToLowerInvariant();
                string sug = "Having " + lower;
                corrections.Add(new GrammarCorrection(
                    verb.Index, verb.Length, verb.Value, sug,
                    "非谓语动词", $"主语主动完成某动作后发生主句动作，作状语应用现在分词完成式「{sug}」。"));
            }

            foreach (Match m in PassivePerceptionMissingToRegex.Matches(text))
            {
                Group verb = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    verb.Index, verb.Length, verb.Value, "to " + verb.Value,
                    "非谓语动词", $"感官/使役动词在被动语态中须还原不定式符号 to，应写作 to {verb.Value}。"));
            }

            foreach (Match m in OnlyFindingUnexpectedRegex.Matches(text))
            {
                Group part = m.Groups[1];
                if (UnexpectedIngToInfinitive.TryGetValue(part.Value, out string inf))
                {
                    corrections.Add(new GrammarCorrection(
                        part.Index, part.Length, part.Value, PreserveCase(part.Value, inf),
                        "非谓语动词", $"表示出乎意料的结果应用「only + 不定式」，改为 only {inf}。"));
                }
            }

            foreach (Match m in TimeWeatherPermittedRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveCase(g.Value, "permitting"),
                    "独立主格", "Time/Weather permitting 为固定主动独立主格结构，应用现在分词 permitting。"));
            }

            foreach (Match m in AbsoluteWorkFinishingRegex.Matches(text))
            {
                Group part = m.Groups[1];
                if (AbsoluteIngToParticiple.TryGetValue(part.Value, out string pp))
                {
                    corrections.Add(new GrammarCorrection(
                        part.Index, part.Length, part.Value, PreserveCase(part.Value, pp),
                        "独立主格", $"独立主格结构中逻辑主语与动作呈被动完成关系，应用过去分词 {pp}。"));
                }
            }

            foreach (Match m in ReducedClauseAskingPassiveRegex.Matches(text))
            {
                Group part = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    part.Index, part.Length, part.Value, PreserveCase(part.Value, "asked"),
                    "非谓语动词", "状语从句省略结构中主语与 ask 呈被动关系（被问及），应用过去分词 asked。"));
            }

            foreach (Match m in ReducedClausePassiveParticipleRegex.Matches(text))
            {
                Group part = m.Groups[1];
                if (ReducedIngToPastParticiple.TryGetValue(part.Value, out string pp))
                {
                    corrections.Add(new GrammarCorrection(
                        part.Index, part.Length, part.Value, PreserveCase(part.Value, pp),
                        "非谓语动词", $"状语从句省略结构中主语与动作呈被动关系，应用过去分词 {pp}。"));
                }
            }

            foreach (Match m in AsConcessionArticleRegex.Matches(text))
            {
                Group art = m.Groups[1];
                Group noun = m.Groups[2];
                int start = art.Index;
                int len = (noun.Index + noun.Length) - start;
                string orig = text.Substring(start, len);
                string sug = char.ToUpperInvariant(noun.Value[0]) + noun.Value.Substring(1);
                corrections.Add(new GrammarCorrection(
                    start, len, orig, sug,
                    "倒装句", $"as 引导让步状语从句倒装时，前置的单数可数名词前须省略冠词，应写作「{sug} as ...」。"));
            }

            foreach (Match m in HardlyThanRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveCase(g.Value, "when"),
                    "连词", "Hardly/Scarcely ... when ... 为固定搭配，不能与 than 混用（No sooner 才配 than）。"));
            }

            foreach (Match m in NoSoonerUninvertedRegex.Matches(text))
            {
                Group subj = m.Groups[2];
                Group aux = m.Groups[3];
                int start = subj.Index;
                int len = (aux.Index + aux.Length) - start;
                string orig = text.Substring(start, len);
                string sug = $"{aux.Value} {subj.Value}";
                corrections.Add(new GrammarCorrection(
                    start, len, orig, sug,
                    "倒装句", $"No sooner 置于句首时，前分句须部分倒装，改为「No sooner {sug}」。"));
            }

            foreach (Match m in NotUntilUninvertedRegex.Matches(text))
            {
                Group subj = m.Groups[1];
                Group verb = m.Groups[2];
                if (InversionPastToBase.TryGetValue(verb.Value, out string baseVerb))
                {
                    int start = subj.Index;
                    int len = (verb.Index + verb.Length) - start;
                    string orig = text.Substring(start, len);
                    string sug = $"did {subj.Value} {baseVerb}";
                    corrections.Add(new GrammarCorrection(
                        start, len, orig, sug,
                        "倒装句", $"Not until 置于句首时，主句须部分倒装，改为「{sug}」。"));
                }
            }

            foreach (Match m in LocativeFullInversionAgreementRegex.Matches(text))
            {
                Group verb = m.Groups[1];
                if (SingularToPluralFullInversionVerbs.TryGetValue(verb.Value, out string pluralVerb))
                {
                    corrections.Add(new GrammarCorrection(
                        verb.Index, verb.Length, verb.Value, PreserveCase(verb.Value, pluralVerb),
                        "主谓一致", $"方位介词短语置于句首引起全部倒装，真正主语为后面复数名词，谓语动词应用 {pluralVerb}。"));
                }
            }

            foreach (Match m in SoAdvUninvertedRegex.Matches(text))
            {
                Group subj = m.Groups[1];
                Group verb = m.Groups[2];
                if (InversionPastToBase.TryGetValue(verb.Value, out string baseVerb))
                {
                    int start = subj.Index;
                    int len = (verb.Index + verb.Length) - start;
                    string orig = text.Substring(start, len);
                    string sug = $"did {subj.Value} {baseVerb}";
                    corrections.Add(new GrammarCorrection(
                        start, len, orig, sug,
                        "倒装句", $"So + 形容词/副词置于句首时，主句须部分倒装，改为「{sug}」。"));
                }
            }

            foreach (Match m in TreatAsIfOwnChildRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveCase(g.Value, "were"),
                    "虚拟语气", "as if/though 表示与现在事实明显相反的比喻时，be 动词应用虚拟语气 were。"));
            }

            foreach (Match m in NoMatterWhoSubjectClauseRegex.Matches(text))
            {
                Group phrase = m.Groups[1];
                string wh = m.Groups[2].Value.ToLowerInvariant();
                string everWord = wh == "who" ? "Whoever" : (wh == "what" ? "Whatever" : "Whichever");
                corrections.Add(new GrammarCorrection(
                    phrase.Index, phrase.Length, phrase.Value, PreserveInitialCase(phrase.Value, everWord),
                    "主语从句", $"no matter + 疑问词只能引导让步状语从句，引导主语从句须用 {everWord}。"));
            }

            foreach (Match m in InitialWhichKnownToAllRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveInitialCase(g.Value, "As"),
                    "定语从句", "非限制性定语从句位于句首时只能用 As，不能用 Which。"));
            }

            foreach (Match m in AbstractStageWhichRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveCase(g.Value, "where"),
                    "定语从句", "stage/point/situation/case 表示抽象地点且从句结构完整时，应用关系副词 where（或 in/at which）。"));
            }

            foreach (Match m in ItIsQualityForSbRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveCase(g.Value, "of"),
                    "介词", "形容词描述人的性格或品质时，固定句型为 It is + adj. + of sb. to do sth.，不用 for。"));
            }

            foreach (Match m in ItWasDurationWhenRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveCase(g.Value, "before"),
                    "连词", "表示“过了多久才……”固定句型为 It was + 时间段 + before ...，不用 when。"));
            }

            foreach (Match m in ThingSpentMoneyRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveCase(g.Value, "cost"),
                    "搭配", "物作主语表示“花费某人多少钱”应用 cost，spend 只能以人作主语。"));
            }

            foreach (Match m in CausalCommaSpliceRegex.Matches(text))
            {
                Group comma = m.Groups[2];
                corrections.Add(new GrammarCorrection(
                    comma.Index, comma.Length, comma.Value, ", so ",
                    "句法", "两个独立完整句子不能仅用逗号直接连接（逗号拼接句），应加连词 so 或改用分号/句号。"));
            }

            foreach (Match m in BothOfThreePlusRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveInitialCase(g.Value, "All"),
                    "代词", "both 仅用于两者，三者及以上应用 all。"));
            }

            foreach (Match m in NoneOfTwoRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveInitialCase(g.Value, "Neither"),
                    "代词", "none 用于三者及以上，两者“都不”应用 neither。"));
            }

            foreach (Match m in AFewUncountableRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveCase(g.Value, "a little"),
                    "限定词", "a few 修饰可数名词复数，修饰不可数名词应用 a little。"));
            }

            foreach (Match m in LittlePluralCountableRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveCase(g.Value, "few"),
                    "限定词", "little 修饰不可数名词，修饰可数名词复数表示“几乎没有”应用 few。"));
            }

            foreach (Match m in TooMuchAdjectiveRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveCase(g.Value, "much too"),
                    "搭配", "修饰形容词表示“太……”应用 much too，too much 用于修饰不可数名词。"));
            }

            foreach (Match m in TooMuchPluralCountableRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveCase(g.Value, "too many"),
                    "限定词", "修饰可数名词复数表示“太多”应用 too many，不能用 too much。"));
            }

            foreach (Match m in ShowOtherOneRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveCase(g.Value, "another"),
                    "代词", "表示三者及以上中的“另一个”应用 another one，不用 other one。"));
            }

            foreach (Match m in NonDurativePerfectForDurationRegex.Matches(text))
            {
                Group v = m.Groups[1];
                string lower = v.Value.ToLowerInvariant();
                string replacement = lower == "died" ? "been dead" : (lower == "bought" ? "had" : "kept");
                corrections.Add(new GrammarCorrection(
                    v.Index, v.Length, v.Value, replacement,
                    "现在完成时", $"与「for + 时间段」连用时不能用短暂性动词 {v.Value}，应转换为延续性表达 {replacement}。"));
            }

            foreach (Match m in NotAtHomeHasBeenToRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveCase(g.Value, "gone"),
                    "现在完成时", "人不在现场表示“去了某地还未回”应用 have/has gone to，have/has been to 表示去过已回。"));
            }

            foreach (Match m in HowLongFutureInDurationRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveCase(g.Value, "soon"),
                    "疑问词", "对「In + 时间段」（多久以后）提问应用 How soon，不用 How long。"));
            }

            foreach (Match m in SoLittleLivingPluralRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveCase(g.Value, "such"),
                    "搭配", "little 表示“年幼/小”而非数量“少”时，前面须用 such（such little children），不用 so。"));
            }

            foreach (Match m in LiedOnSurfaceRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveCase(g.Value, "lay"),
                    "动词形式", "表示“躺”的 lie 过去式是 lay（lied 表示“撒谎”）。"));
            }

            foreach (Match m in SunRaisesRegex.Matches(text))
            {
                Group g = m.Groups[1];
                corrections.Add(new GrammarCorrection(
                    g.Index, g.Length, g.Value, PreserveCase(g.Value, "rises"),
                    "动词搭配", "表示太阳“升起”是不及物动词 rise，第三人称单数为 rises（raise 为及物动词“举起/筹集”）。"));
            }
        }

        private static string ResolveBeVerbForSubject(string subject, bool past)
        {
            if (subject.Equals("I", StringComparison.OrdinalIgnoreCase)) return past ? "was" : "am";
            if (subject.Equals("he", StringComparison.OrdinalIgnoreCase) ||
                subject.Equals("she", StringComparison.OrdinalIgnoreCase) ||
                subject.Equals("it", StringComparison.OrdinalIgnoreCase))
                return past ? "was" : "is";
            return past ? "were" : "are";
        }

        private static void CheckTenseAndAgreement(string text, List<GrammarCorrection> corrections, bool includeHeuristics)
        {
            foreach (Match match in PronounBeAgreementRegex.Matches(text))
            {
                string subject = match.Groups[1].Value;
                string verb = match.Groups[2].Value;
                if (!IsStandalonePronounSubject(text, match.Index, subject, allowCoordinatedPlural: false))
                    continue;
                string expected = ResolveBeVerbForSubject(subject, verb.Equals("was", StringComparison.OrdinalIgnoreCase));
                if (verb.Equals(expected, StringComparison.OrdinalIgnoreCase)) continue;
                corrections.Add(new GrammarCorrection(match.Groups[2].Index, verb.Length, verb,
                    PreserveCase(verb, expected), "主谓一致", $"主语「{subject}」对应的 be 动词应为 {expected}。"));
            }

            foreach (Match match in SubjectVerbRegex.Matches(text))
            {
                string subject = match.Groups[1].Value;
                string verb = match.Groups[2].Value;
                if (!(subject.Equals("I", StringComparison.OrdinalIgnoreCase) ||
                      subject.Equals("you", StringComparison.OrdinalIgnoreCase) ||
                      subject.Equals("we", StringComparison.OrdinalIgnoreCase) ||
                      subject.Equals("they", StringComparison.OrdinalIgnoreCase)) ||
                    !ThirdPersonToBaseVerbs.TryGetValue(verb, out string baseVerb) ||
                    IsPrecededByAuxiliaryOrTo(text, match.Index) ||
                    !IsStandalonePronounSubject(text, match.Index, subject, allowCoordinatedPlural: true)) continue;
                corrections.Add(new GrammarCorrection(match.Groups[2].Index, verb.Length, verb,
                    PreserveCase(verb, baseVerb), "主谓一致", $"主语「{subject}」后使用动词原形 {baseVerb}。"));
            }

            foreach (Match match in NegativeBeStativeRegex.Matches(text))
            {
                string subject = match.Groups[1].Value;
                string beVerb = match.Groups[2].Value;
                string verb = match.Groups[3].Value;
                if (!BeStativeThirdPersonVerbs.ContainsKey(verb)) continue;
                string nextWord = ReadNextWordInSameClause(text, match.Index + match.Length);
                if (BeVerbNounFollowUps.Contains(nextWord)) continue;
                string aux = beVerb.Equals("was", StringComparison.OrdinalIgnoreCase) || beVerb.Equals("were", StringComparison.OrdinalIgnoreCase)
                    ? "did" : ResolveBeVerbForSubject(subject, false) == "is" ? "does" : "do";
                corrections.Add(new GrammarCorrection(match.Index, match.Length, match.Value,
                    $"{subject} {aux} not {verb.ToLowerInvariant()}", "否定句", "实义动词的否定需要 do/does/did not，保留原句否定含义。"));
            }

            foreach (Match match in PerfectParticipleRegex.Matches(text))
            {
                string verb = match.Groups[2].Value;
                if (!IncorrectPerfectParticiples.TryGetValue(verb, out string participle)) continue;
                string nextWord = ReadNextWordInSameClause(text, match.Index + match.Length);
                if (IsLikelyCompoundHeadNoun(nextWord)) continue;
                corrections.Add(new GrammarCorrection(match.Groups[2].Index, verb.Length, verb,
                    PreserveCase(verb, participle), "完成时", "完成时的 have/has/had 后使用过去分词。"));
            }

            foreach (Match match in PassiveParticipleRegex.Matches(text))
            {
                string verb = match.Groups[1].Value;
                if (!PassiveParticiples.TryGetValue(verb, out string participle)) continue;
                corrections.Add(new GrammarCorrection(match.Groups[1].Index, verb.Length, verb,
                    PreserveCase(verb, participle), "被动语态", "be + 过去分词 + by 表示被动语态。"));
            }

            foreach (Match match in DidPastVerbRegex.Matches(text))
            {
                string prefix = match.Groups[1].Value;
                string verb = match.Groups[2].Value;
                if (!HasAuxiliaryNegation(prefix) && IsPrecededBySubjectPronoun(text, match.Index))
                    continue;
                if (PastToBaseVerbs.TryGetValue(verb, out string baseVerb) || ThirdPersonToBaseVerbs.TryGetValue(verb, out baseVerb))
                {
                    corrections.Add(new GrammarCorrection(
                        match.Index,
                        match.Length,
                        match.Value,
                        prefix + " " + PreserveCase(verb, baseVerb),
                        "时态",
                        $"助动词 did/didn't 后面的实义动词要还原为原形 {baseVerb}。"));
                }
            }

            foreach (Match match in DoesThirdPersonRegex.Matches(text))
            {
                string prefix = match.Groups[1].Value;
                string verb = match.Groups[2].Value;
                if (!HasAuxiliaryNegation(prefix) && IsPrecededBySubjectPronoun(text, match.Index))
                    continue;
                if (ThirdPersonToBaseVerbs.TryGetValue(verb, out string baseVerb) || PastToBaseVerbs.TryGetValue(verb, out baseVerb))
                {
                    corrections.Add(new GrammarCorrection(
                        match.Index,
                        match.Length,
                        match.Value,
                        prefix + " " + PreserveCase(verb, baseVerb),
                        "时态",
                        $"助动词 does/doesn't 后面的动词要还原为原形 {baseVerb}。"));
                }
            }

            foreach (Match match in BeBaseVerbRegex.Matches(text))
            {
                string prefix = match.Groups[1].Value;
                string verb = match.Groups[2].Value;
                string nextWord = ReadNextWordInSameClause(text, match.Index + match.Length);
                if (nextWord.Length > 0 && BeVerbNounFollowUps.Contains(nextWord))
                    continue;
                if (BeStativeThirdPersonVerbs.TryGetValue(verb, out string thirdPersonForm))
                {
                    string subject = ExtractSubjectFromBePrefix(prefix, out bool isThirdSingular, out bool isPastTense);
                    string fixedVerb = isPastTense && BeStativePastVerbs.TryGetValue(verb, out string pastForm)
                        ? pastForm
                        : (isThirdSingular ? thirdPersonForm : verb.ToLowerInvariant());
                    string suggestion = $"{subject} {fixedVerb}";
                    corrections.Add(new GrammarCorrection(
                        match.Index,
                        match.Length,
                        match.Value,
                        suggestion,
                        "动词用法",
                        $"「{verb.ToLowerInvariant()}」是实义动词，不能和 be 动词连用，应去掉 be 动词直接说「{suggestion}」。"));
                    continue;
                }
                if (ProgressiveIngVerbs.TryGetValue(verb, out string ingVerb))
                {
                    // Never rewrite passive voice ("The book was write by...", "It is read by...") into progressive -ing.
                    if (nextWord.Equals("by", StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (!includeHeuristics && !StrictlyIntransitiveProgressiveVerbs.Contains(verb))
                        continue;
                    if ((verb.Equals("read", StringComparison.OrdinalIgnoreCase) ||
                         verb.Equals("run", StringComparison.OrdinalIgnoreCase)) &&
                        (prefix.StartsWith("it ", StringComparison.OrdinalIgnoreCase) ||
                         prefix.StartsWith("it'", StringComparison.OrdinalIgnoreCase) ||
                         prefix.StartsWith("they ", StringComparison.OrdinalIgnoreCase) ||
                         prefix.StartsWith("they'", StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }
                    corrections.Add(new GrammarCorrection(
                        match.Index,
                        match.Length,
                        match.Value,
                        prefix + " " + ingVerb,
                        "时态",
                        $"be 动词后不能直接接动词原形「{verb.ToLowerInvariant()}」，表示正在进行应改为现在分词「{ingVerb}」。"));
                }
            }

            // Catch "what is happen", "something is happen", "the weather is rain", "the boy is go", etc.
            foreach (Match match in AnyBePureVerbRegex.Matches(text))
            {
                string beVerb = match.Groups[1].Value;
                string verb = match.Groups[2].Value;
                if (!AnyBeUnambiguousBaseVerbs.Contains(verb))
                    continue;
                if (!ProgressiveIngVerbs.TryGetValue(verb, out string ingVerb))
                    continue;
                string nextWord = ReadNextWordInSameClause(text, match.Index + match.Length);
                if (nextWord.Length > 0 && (BeVerbNounFollowUps.Contains(nextWord) ||
                                            nextWord.Equals("by", StringComparison.OrdinalIgnoreCase)))
                    continue;
                // In StrictHighPrecision mode (with LLM active), leave transitive verbs like "was write" to the LLM
                // so passive voice ("was written") is never miscorrected into progressive ("was writing").
                if (!includeHeuristics && !StrictlyIntransitiveProgressiveVerbs.Contains(verb))
                    continue;
                corrections.Add(new GrammarCorrection(
                    match.Index,
                    match.Length,
                    match.Value,
                    beVerb + " " + ingVerb,
                    "时态",
                    $"be 动词「{beVerb.ToLowerInvariant()}」后不能接动词原形「{verb.ToLowerInvariant()}」，应改为进行时「{beVerb.ToLowerInvariant()} {ingVerb}」。"));
            }

            // Check subject-verb agreement & past tense per clause (heuristic: multi-clause tense mixing
            // like "I know he went yesterday" requires syntactic parsing, so only run in Full fallback mode).
            if (!includeHeuristics) return;

            foreach (Match match in SubjectVerbRegex.Matches(text))
            {
                string subject = match.Groups[1].Value;
                string verb = match.Groups[2].Value;

                // Avoid triggering after modal/auxiliary verbs like "will go", "can go", "to go", "did I go",
                // or on non-subject pronouns such as "The dogs near it play in the park." / "Tom and he go to school."
                if (IsPrecededByAuxiliaryOrTo(text, match.Index) ||
                    !IsStandalonePronounSubject(text, match.Index, subject, allowCoordinatedPlural: false))
                    continue;

                string clause = ExtractLocalClause(text, match.Index);
                int subjectIndex = clause.IndexOf(match.Value, StringComparison.OrdinalIgnoreCase);
                if (subjectIndex >= 0)
                {
                    Match subordinate = FollowingSubordinateClauseRegex.Match(clause, subjectIndex + match.Length);
                    if (subordinate.Success) clause = clause.Substring(0, subordinate.Index);
                }
                bool clauseHasPastMarker = ClauseRequiresPastSimple(clause);

                if (clauseHasPastMarker)
                {
                    string nextWord = ReadNextWordInSameClause(text, match.Index + match.Length);
                    // Do not convert valid present continuous ("I am talking about last weekend.")
                    // or present perfect ("I have lived here since last year.") into past simple.
                    if ((verb.Equals("am", StringComparison.OrdinalIgnoreCase) ||
                         verb.Equals("is", StringComparison.OrdinalIgnoreCase) ||
                         verb.Equals("are", StringComparison.OrdinalIgnoreCase)) &&
                        nextWord.Length > 3 && nextWord.EndsWith("ing", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    if ((verb.Equals("have", StringComparison.OrdinalIgnoreCase) ||
                         verb.Equals("has", StringComparison.OrdinalIgnoreCase)) &&
                        IsLikelyPresentPerfectContinuation(nextWord))
                    {
                        continue;
                    }

                    string tenseBase = ThirdPersonToBaseVerbs.TryGetValue(verb, out string presentBase) ? presentBase : verb;
                    if (PastTenseVerbs.TryGetValue(tenseBase, out string past))
                    {
                        // "you/we/they" use "were", "I/he/she/it" use "was".
                        if (verb.Equals("are", StringComparison.OrdinalIgnoreCase)) past = "were";
                        else if (verb.Equals("am", StringComparison.OrdinalIgnoreCase) || verb.Equals("is", StringComparison.OrdinalIgnoreCase)) past = "was";

                        corrections.Add(new GrammarCorrection(
                            match.Index,
                            match.Length,
                            match.Value,
                            subject + " " + past,
                            "时态",
                            $"句中含有过去时间标志，动词「{verb}」需改为一般过去式 {past}。"));
                    }
                }
                else if (subject.Equals("he", StringComparison.OrdinalIgnoreCase) ||
                         subject.Equals("she", StringComparison.OrdinalIgnoreCase) ||
                         subject.Equals("it", StringComparison.OrdinalIgnoreCase))
                {
                    if (verb.Equals("do", StringComparison.OrdinalIgnoreCase) &&
                        ReadNextWordInSameClause(text, match.Index + match.Length).Equals("not", StringComparison.OrdinalIgnoreCase))
                        continue;

                    // Protect High School mandative subjunctive: "I suggest that he go...",
                    // "The teacher insisted that she study harder."
                    if (IsInMandativeSubjunctiveClause(text, match.Index))
                        continue;

                    if (ThirdPersonSingularVerbs.TryGetValue(verb, out string thirdPerson))
                    {
                        corrections.Add(new GrammarCorrection(
                            match.Index,
                            match.Length,
                            match.Value,
                            subject + " " + thirdPerson,
                            "时态",
                            $"一般现在时中主语「{subject}」是第三人称单数，动词需用 {thirdPerson}。"));
                    }
                }
            }
        }

        private static string ExtractLocalClause(string text, int index)
        {
            int start = index;
            while (start > 0)
            {
                char ch = text[start - 1];
                if (ch == '.' || ch == '!' || ch == '?' || ch == ';' || ch == '\n' || ch == ',')
                    break;
                start--;
            }

            int end = index;
            while (end < text.Length)
            {
                char ch = text[end];
                if (ch == '.' || ch == '!' || ch == '?' || ch == ';' || ch == '\n' || ch == ',')
                    break;
                end++;
            }

            // Also split on coordinating conjunctions (" and " / " but ") between independent clauses.
            string span = text.Substring(start, end - start);
            int rel = index - start;
            int leftAnd = FindConjunctionBefore(span, rel);
            if (leftAnd >= 0) start += leftAnd;
            int rightAnd = FindConjunctionAfter(span, rel);
            if (rightAnd >= 0) end = (start - (leftAnd >= 0 ? leftAnd : 0)) + rightAnd;

            string localClause = text.Substring(start, Math.Max(0, end - start));

            // Include a leading sentence-initial time adverbial separated by a comma
            // (e.g. "Yesterday, I go to the park." / "Last week, she eat an apple."),
            // while avoiding bleed across coordinated clauses like "..., and she is happy."
            if (leftAnd < 0 && start > 0 && text[start - 1] == ',')
            {
                string trimmedLocal = localClause.TrimStart();
                bool startsWithCoord =
                    trimmedLocal.StartsWith("and ", StringComparison.OrdinalIgnoreCase) ||
                    trimmedLocal.StartsWith("but ", StringComparison.OrdinalIgnoreCase) ||
                    trimmedLocal.StartsWith("so ", StringComparison.OrdinalIgnoreCase) ||
                    trimmedLocal.StartsWith("or ", StringComparison.OrdinalIgnoreCase);
                if (!startsWithCoord)
                {
                    int leadStart = start - 1;
                    while (leadStart > 0)
                    {
                        char ch = text[leadStart - 1];
                        if (ch == '.' || ch == '!' || ch == '?' || ch == ';' || ch == '\n' || ch == ',')
                            break;
                        leadStart--;
                    }
                    string leadingSegment = text.Substring(leadStart, (start - 1) - leadStart).Trim();
                    if (leadingSegment.Length > 0 && leadingSegment.Length <= 36 &&
                        PastMarkerRegex.IsMatch(leadingSegment) &&
                        !SubjectVerbRegex.IsMatch(leadingSegment))
                    {
                        return leadingSegment + ", " + localClause;
                    }
                }
            }

            return localClause;
        }

        private static int FindConjunctionBefore(string span, int pos)
        {
            int best = -1;
            foreach (string conj in new[] { " and ", " but " })
            {
                int idx = span.LastIndexOf(conj, pos, StringComparison.OrdinalIgnoreCase);
                if (idx >= 0 && idx + conj.Length > best)
                    best = idx + conj.Length;
            }
            return best;
        }

        private static int FindConjunctionAfter(string span, int pos)
        {
            int best = -1;
            foreach (string conj in new[] { " and ", " but " })
            {
                int idx = span.IndexOf(conj, pos, StringComparison.OrdinalIgnoreCase);
                if (idx >= 0 && (best < 0 || idx < best))
                    best = idx;
            }
            return best;
        }

        private static void CheckPrepositions(string text, List<GrammarCorrection> corrections, bool includeHeuristics)
        {
            foreach (Match match in GoodBadInSkillRegex.Matches(text))
            {
                string adj = match.Groups[1].Value;
                int phraseLength = adj.Length + 3; // "<adj> in"
                // Find exact end of "in" within match (supports variable whitespace)
                int inIdx = match.Value.IndexOf("in", adj.Length, StringComparison.OrdinalIgnoreCase);
                if (inIdx > 0) phraseLength = inIdx + 2;
                string originalPhrase = text.Substring(match.Index, phraseLength);
                string suggestedPhrase = adj + " at";
                string meaning = adj.Equals("good", StringComparison.OrdinalIgnoreCase) ? "擅长某事" : "不擅长某事";
                corrections.Add(new GrammarCorrection(
                    match.Index,
                    phraseLength,
                    originalPhrase,
                    suggestedPhrase,
                    "介词",
                    $"表示“{meaning}”时固定搭配为 {adj.ToLowerInvariant()} at，不用 {adj.ToLowerInvariant()} in。"));
            }

            foreach (PhraseRule rule in PrepositionPhraseRules)
            {
                int searchStart = 0;
                while (searchStart < text.Length)
                {
                    int index = text.IndexOf(rule.Source, searchStart, StringComparison.OrdinalIgnoreCase);
                    if (index < 0) break;
                    if (IsWholePhrase(text, index, rule.Source.Length))
                    {
                        string original = text.Substring(index, rule.Source.Length);
                        corrections.Add(new GrammarCorrection(
                            index,
                            original.Length,
                            original,
                            PreserveInitialCase(original, rule.Suggestion),
                            rule.Category,
                            rule.Explanation));
                    }
                    searchStart = index + rule.Source.Length;
                }
            }

            foreach (Match match in MonthSeasonPrepositionRegex.Matches(text))
            {
                string prep = match.Groups[1].Value;
                string unit = match.Groups[2].Value;
                int end = match.Index + match.Length;
                if (!includeHeuristics && (!ScheduledMonthRegex.IsMatch(text.Substring(0, match.Index)) ||
                    !Regex.IsMatch(text.Substring(end), @"^\s*(?:[.!?]|$)"))) continue;
                if (prep.Equals("on", StringComparison.OrdinalIgnoreCase) &&
                    (IsFollowedByDateOrDayNumber(text, end) || SeasonOnCompoundFollowers.Contains(ReadNextWordInSameClause(text, end))))
                    continue;
                corrections.Add(new GrammarCorrection(match.Index, match.Length, match.Value,
                    PreserveInitialCase(match.Value, "in " + unit), "介词", $"月份或季节「{unit}」前的时间介词应使用 in。"));
            }

            if (includeHeuristics)
            {
                foreach (Match match in DayPrepositionRegex.Matches(text))
                {
                    string day = match.Groups[2].Value;
                    corrections.Add(new GrammarCorrection(
                        match.Index,
                        match.Length,
                        match.Value,
                        PreserveInitialCase(match.Value, "on " + day),
                        "介词",
                        $"星期「{day}」前的时间介词应使用 on。"));
                }

                foreach (Match match in PartOfDayPrepositionRegex.Matches(text))
                {
                    string prep = match.Groups[1].Value;
                    string part = match.Groups[2].Value;
                    // Specific day's part of day uses "on" ("on the morning of June 1st").
                    if (prep.Equals("on", StringComparison.OrdinalIgnoreCase) &&
                        ReadNextWordInSameClause(text, match.Index + match.Length).Equals("of", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    corrections.Add(new GrammarCorrection(
                        match.Index,
                        match.Length,
                        match.Value,
                        PreserveInitialCase(match.Value, "in " + part),
                        "介词",
                        $"泛指早/中/晚（{part}）时时间介词应使用 in。"));
                }

                foreach (Match match in ClockPrepositionRegex.Matches(text))
                {
                    string clock = match.Groups[2].Value;
                    corrections.Add(new GrammarCorrection(
                        match.Index,
                        match.Length,
                        match.Value,
                        PreserveInitialCase(match.Value, "at " + clock),
                        "介词",
                        $"具体钟点「{clock}」前的时间介词应使用 at。"));
                }
            }

            foreach (Match match in ListenMissingToRegex.Matches(text))
            {
                string verb = match.Groups[1].Value;
                string obj = match.Groups[2].Value;
                corrections.Add(new GrammarCorrection(
                    match.Index,
                    match.Length,
                    match.Value,
                    verb + " to " + obj,
                    "介词",
                    "动词 listen 后接宾语时必须加上介词 to（listen to）。"));
            }

            foreach (Match match in GoToHomeRegex.Matches(text))
            {
                string verb = match.Groups[1].Value;
                string place = match.Groups[2].Value;
                corrections.Add(new GrammarCorrection(
                    match.Index,
                    match.Length,
                    match.Value,
                    verb + " " + place,
                    "介词",
                    $"「{place}」在这里是地点副词，前面不加介词 to。"));
            }

            foreach (Match match in WaitMissingForRegex.Matches(text))
            {
                string verb = match.Groups[1].Value;
                string obj = match.Groups[2].Value;
                corrections.Add(new GrammarCorrection(
                    match.Index,
                    match.Length,
                    match.Value,
                    verb + " for " + obj,
                    "介词",
                    "表示“等待某人/某物”应使用固定搭配 wait for。"));
            }

            foreach (Match match in BareTransportInRegex.Matches(text))
            {
                string vehicle = match.Groups[2].Value;
                corrections.Add(new GrammarCorrection(
                    match.Index,
                    match.Length,
                    match.Value,
                    PreserveInitialCase(match.Value, "by " + vehicle),
                    "介词",
                    $"表示乘坐交通工具（不加冠词）应使用 by {vehicle.ToLowerInvariant()}，不用 in {vehicle.ToLowerInvariant()}。"));
            }

            foreach (Match match in PlaySportTheRegex.Matches(text))
            {
                string verb = match.Groups[1].Value;
                string sport = match.Groups[2].Value;
                corrections.Add(new GrammarCorrection(
                    match.Index,
                    match.Length,
                    match.Value,
                    verb + " " + sport,
                    "冠词",
                    $"球类/棋类运动「{sport}」前面不加定冠词 the。"));
            }

            foreach (Match match in PlayInstrumentMissingTheRegex.Matches(text))
            {
                string nextWord = ReadNextWordInSameClause(text, match.Index + match.Length);
                if (IsLikelyCompoundHeadNoun(nextWord) || nextWord.Equals("music", StringComparison.OrdinalIgnoreCase) ||
                    nextWord.Equals("chords", StringComparison.OrdinalIgnoreCase) || nextWord.Equals("pieces", StringComparison.OrdinalIgnoreCase) ||
                    nextWord.Equals("songs", StringComparison.OrdinalIgnoreCase))
                    continue;
                string verb = match.Groups[1].Value;
                string instrument = match.Groups[2].Value;
                corrections.Add(new GrammarCorrection(
                    match.Index,
                    match.Length,
                    match.Value,
                    verb + " the " + instrument,
                    "冠词",
                    $"演奏乐器「{instrument}」前面通常要加定冠词 the。"));
            }
        }

        private static string ReadNextWordInSameClause(string text, int startIndex)
        {
            int i = startIndex;
            while (i < text.Length && char.IsWhiteSpace(text[i]))
            {
                if (text[i] == '\n' || text[i] == '\r') return string.Empty;
                i++;
            }
            if (i >= text.Length || !char.IsLetter(text[i])) return string.Empty;
            int wordStart = i;
            while (i < text.Length && (char.IsLetter(text[i]) || text[i] == '-')) i++;
            return text.Substring(wordStart, i - wordStart);
        }

        private static bool IsLikelyCompoundHeadNoun(string word)
        {
            if (string.IsNullOrEmpty(word)) return false;
            if (CompoundHeadNouns.Contains(word) || CountableNounPluralSet.Contains(word))
                return true;
            // Allow unknown plural nouns to act as compound heads (e.g. "two book reviews"),
            // while never treating common function words, adverbs, or 3rd-person verbs
            // ("this", "was", "always", "helps", etc.) as compound head nouns.
            return word.Length > 2 && word.EndsWith("s", StringComparison.OrdinalIgnoreCase) &&
                !word.EndsWith("ss", StringComparison.OrdinalIgnoreCase) &&
                !NonCompoundSFollowers.Contains(word) &&
                !ThirdPersonToBaseVerbs.ContainsKey(word);
        }

        private static readonly HashSet<string> PossessiveGerundPredicateVerbs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "helps", "helped", "makes", "made", "shows", "showed", "means", "meant",
            "proves", "proved", "lets", "allows", "allowed", "causes", "caused",
            "keeps", "kept", "brings", "brought", "gives", "gave", "saves", "saved",
            "annoys", "annoyed", "bothers", "bothered", "pleases", "pleased",
            "surprises", "surprised", "impresses", "impressed", "encourages", "encouraged",
            "inspires", "inspired", "matters", "mattered", "counts", "counted",
            "works", "worked", "seems", "seemed", "sounds", "sounded", "feels", "felt", "looks", "looked"
        };

        private static readonly HashSet<string> CoordinatedPronounBlockers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "and", "or", "nor", "letter", "word", "pronoun", "symbol"
        };

        private static readonly HashSet<string> MetalinguisticOrDisjunctiveBlockers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "or", "nor", "letter", "word", "pronoun", "symbol"
        };

        private static readonly HashSet<string> AmbiguousPronounClauseStarters = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "that", "because", "since", "when", "while", "where", "if", "unless", "although", "though",
            "whether", "once", "whenever", "wherever", "what", "why", "how",
            "maybe", "perhaps", "actually", "hopefully", "probably", "certainly", "surely", "obviously",
            "suddenly", "finally", "today", "yesterday", "tomorrow", "now", "then", "so", "yet"
        };

        private static readonly HashSet<string> SubjectPronouns = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "I", "you", "we", "they", "he", "she", "it"
        };

        private static bool IsValidPossessiveGerundContext(string text, Match match) =>
            GerundObjectPrefixRegex.IsMatch(text.Substring(0, match.Index));

        private static bool IsInMandativeSubjunctiveClause(string text, int subjectIndex)
        {
            if (subjectIndex <= 0) return false;
            int sentenceStart = subjectIndex;
            while (sentenceStart > 0 && ".!?;\r\n".IndexOf(text[sentenceStart - 1]) < 0)
                sentenceStart--;
            string prefix = text.Substring(sentenceStart, subjectIndex - sentenceStart);
            return MandativeSubjunctivePrefixRegex.IsMatch(prefix);
        }

        private static bool IsValidPossessiveSpeakingEnglishGerund(string text, Match match, string nextWord) =>
            IsValidPossessiveGerundContext(text, match) ||
            IsLikelyCompoundHeadNoun(nextWord) ||
            PossessiveGerundPredicateVerbs.Contains(nextWord);

        private static bool HasAuxiliaryNegation(string prefix) =>
            prefix.IndexOf("not", StringComparison.OrdinalIgnoreCase) >= 0 ||
            prefix.IndexOf("n't", StringComparison.OrdinalIgnoreCase) >= 0 ||
            prefix.IndexOf("n’t", StringComparison.OrdinalIgnoreCase) >= 0;

        private static bool IsPrecededBySubjectPronoun(string text, int index)
        {
            string prev = ReadPreviousWord(text, index, out bool afterClauseBoundary);
            return !afterClauseBoundary && prev.Length > 0 && SubjectPronouns.Contains(prev);
        }

        private static bool IsStandalonePronounSubject(string text, int pronounIndex, string pronoun, bool allowCoordinatedPlural)
        {
            string prev = ReadPreviousWord(text, pronounIndex, out bool afterClauseBoundary);
            if (afterClauseBoundary)
                return true;

            // "you" and "it" have identical nominative and accusative forms and frequently appear as objects
            // of prepositions or verbs right before the matrix verb ("One of you is...",
            // "The person who helped you is...", "The students behind it are...").
            if (pronoun.Equals("you", StringComparison.OrdinalIgnoreCase) ||
                pronoun.Equals("it", StringComparison.OrdinalIgnoreCase))
            {
                return prev.Length > 0 && AmbiguousPronounClauseStarters.Contains(prev);
            }

            if (prev == "&")
                return allowCoordinatedPlural;

            HashSet<string> blockers = allowCoordinatedPlural
                ? MetalinguisticOrDisjunctiveBlockers
                : CoordinatedPronounBlockers;
            return !blockers.Contains(prev);
        }

        private static string ReadPreviousWord(string text, int index, out bool afterClauseBoundary)
        {
            afterClauseBoundary = false;
            int end = index - 1;
            while (end >= 0 && char.IsWhiteSpace(text[end])) end--;
            if (end < 0)
            {
                afterClauseBoundary = true;
                return string.Empty;
            }

            char ch = text[end];
            if (ch == '&')
                return "&";

            if (".!?;:,\r\n\"'“”‘’([—–-".IndexOf(ch) >= 0)
            {
                afterClauseBoundary = true;
                return string.Empty;
            }

            int start = end;
            while (start > 0 && (char.IsLetter(text[start - 1]) || text[start - 1] == '\'' || text[start - 1] == '’'))
                start--;
            return text.Substring(start, end - start + 1);
        }

        private static readonly Dictionary<string, string> ExtraVerbToBase =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["taught"] = "teach", ["caught"] = "catch", ["thought"] = "think", ["fought"] = "fight",
                ["built"] = "build", ["sent"] = "send", ["spent"] = "spend", ["lent"] = "lend", ["lost"] = "lose",
                ["kept"] = "keep", ["felt"] = "feel", ["meant"] = "mean", ["paid"] = "pay", ["sold"] = "sell",
                ["heard"] = "hear", ["held"] = "hold", ["stood"] = "stand", ["understood"] = "understand",
                ["sat"] = "sit", ["won"] = "win", ["led"] = "lead", ["fed"] = "feed",
                ["gone"] = "go", ["done"] = "do", ["seen"] = "see", ["been"] = "be", ["written"] = "write",
                ["spoken"] = "speak", ["broken"] = "break", ["chosen"] = "choose", ["driven"] = "drive",
                ["eaten"] = "eat", ["fallen"] = "fall", ["forgotten"] = "forget", ["given"] = "give",
                ["known"] = "know", ["ridden"] = "ride", ["risen"] = "rise", ["taken"] = "take",
                ["thrown"] = "throw", ["grown"] = "grow", ["flown"] = "fly", ["drawn"] = "draw",
                ["shown"] = "show", ["begun"] = "begin", ["drunk"] = "drink", ["rung"] = "ring",
                ["sung"] = "sing", ["swum"] = "swim", ["worn"] = "wear", ["torn"] = "tear",
                ["hidden"] = "hide", ["bitten"] = "bite", ["beaten"] = "beat", ["shaken"] = "shake",
                ["woken"] = "wake", ["stolen"] = "steal", ["frozen"] = "freeze", ["gotten"] = "get",
                ["sang"] = "sing", ["drew"] = "draw", ["flew"] = "fly", ["knew"] = "know", ["began"] = "begin",
                ["chose"] = "choose", ["drove"] = "drive", ["fell"] = "fall", ["grew"] = "grow",
                ["rode"] = "ride", ["spoke"] = "speak", ["stole"] = "steal", ["threw"] = "throw", ["wore"] = "wear",
                ["tore"] = "tear", ["hid"] = "hide", ["bit"] = "bite", ["shook"] = "shake", ["woke"] = "wake",
                ["froze"] = "freeze", ["rang"] = "ring", ["rose"] = "rise", ["blew"] = "blow", ["sank"] = "sink",
                ["sunk"] = "sink", ["bore"] = "bear", ["swore"] = "swear", ["sworn"] = "swear", ["struck"] = "strike",
                ["dug"] = "dig", ["hung"] = "hang", ["lit"] = "light", ["shot"] = "shoot", ["dealt"] = "deal",
                ["bent"] = "bend", ["swept"] = "sweep", ["wept"] = "weep", ["crept"] = "creep", ["leapt"] = "leap",
                ["slid"] = "slide", ["forgave"] = "forgive", ["forgiven"] = "forgive", ["forbade"] = "forbid",
                ["forbidden"] = "forbid", ["sought"] = "seek", ["mistook"] = "mistake", ["mistaken"] = "mistake",
                ["overcame"] = "overcome", ["shone"] = "shine", ["spelt"] = "spell", ["burnt"] = "burn",
                ["learnt"] = "learn", ["dreamt"] = "dream", ["smelt"] = "smell"
            };

        private static readonly Dictionary<string, string> IrregularWordRoots =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["men"] = "man", ["women"] = "woman", ["children"] = "child", ["childs"] = "child",
                ["feet"] = "foot", ["foots"] = "foot", ["teeth"] = "tooth", ["tooths"] = "tooth",
                ["mice"] = "mouse", ["mouses"] = "mouse", ["geese"] = "goose", ["people"] = "person",
                ["oxen"] = "ox", ["leaves"] = "leaf", ["knives"] = "knife", ["wives"] = "wife",
                ["lives"] = "life", ["wolves"] = "wolf", ["shelves"] = "shelf", ["halves"] = "half",
                ["thieves"] = "thief", ["better"] = "good", ["best"] = "good", ["worse"] = "bad", ["worst"] = "bad"
            };

        public static bool AreVerbForms(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            string Base(string v) => PastToBaseVerbs.TryGetValue(v, out string root) ||
                ThirdPersonToBaseVerbs.TryGetValue(v, out root) ||
                IngToBaseVerbs.TryGetValue(v, out root) ||
                ExtraVerbToBase.TryGetValue(v, out root) ? root : v;
            string baseA = Base(a), baseB = Base(b);
            if (baseA.Equals(baseB, StringComparison.OrdinalIgnoreCase)) return true;
            if ((IncorrectPerfectParticiples.TryGetValue(a, out string ppA) && ppA.Equals(b, StringComparison.OrdinalIgnoreCase)) ||
                (IncorrectPerfectParticiples.TryGetValue(b, out string ppB) && ppB.Equals(a, StringComparison.OrdinalIgnoreCase)))
                return true;
            return MatchesOverregularizedEd(a, baseB) || MatchesOverregularizedEd(b, baseA);
        }

        private static bool MatchesOverregularizedEd(string candidate, string targetBase)
        {
            if (candidate.Length <= 3 || !candidate.EndsWith("ed", StringComparison.OrdinalIgnoreCase)) return false;
            string stem2 = candidate.Substring(0, candidate.Length - 2);
            if (stem2.Equals(targetBase, StringComparison.OrdinalIgnoreCase)) return true;
            string stem1 = candidate.Substring(0, candidate.Length - 1);
            if (stem1.Equals(targetBase, StringComparison.OrdinalIgnoreCase)) return true;
            if (stem2.Length >= 2 && char.ToLowerInvariant(stem2[stem2.Length - 1]) == char.ToLowerInvariant(stem2[stem2.Length - 2]) &&
                stem2.Substring(0, stem2.Length - 1).Equals(targetBase, StringComparison.OrdinalIgnoreCase))
                return true;
            if (stem2.EndsWith("i", StringComparison.OrdinalIgnoreCase) &&
                (stem2.Substring(0, stem2.Length - 1) + "y").Equals(targetBase, StringComparison.OrdinalIgnoreCase))
                return true;
            return false;
        }

        public static bool AreIrregularWordForms(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            string Root(string w) => IrregularWordRoots.TryGetValue(w, out string r) ? r :
                IrregularPluralTypos.TryGetValue(w, out string p) && IrregularWordRoots.TryGetValue(p, out r) ? r : w;
            return Root(a).Equals(Root(b), StringComparison.OrdinalIgnoreCase);
        }

        internal static bool IsProtectedModelCorrection(string text, int start, int length, string suggestion)
        {
            int end = start + length;
            foreach (Match match in DatedScheduleRegex.Matches(text))
            {
                Group verb = match.Groups[2];
                if (start >= verb.Index + verb.Length || end <= verb.Index) continue;
                string auxiliary = match.Groups[1].Value.Equals("I", StringComparison.OrdinalIgnoreCase) ? "am" : "are";
                string progressive = ProgressiveIngVerbs.TryGetValue(verb.Value, out string form) ? form : verb.Value + "ing";
                string changed = text.Remove(start, length).Insert(start, suggestion);
                string pattern = text.Remove(verb.Index, verb.Length);
                if (changed.Equals(pattern.Insert(verb.Index, auxiliary + " " + progressive), StringComparison.OrdinalIgnoreCase) ||
                    changed.Equals(pattern.Insert(verb.Index, "will " + verb.Value), StringComparison.OrdinalIgnoreCase)) return true;
            }
            foreach (Match match in ThereAreSingularRegex.Matches(text))
            {
                Group verb = match.Groups[2];
                if (start < verb.Index + verb.Length && end > verb.Index &&
                    PluralQuantityRegex.IsMatch(text, match.Groups[4].Index) &&
                    Regex.IsMatch(suggestion, @"\bis\b", RegexOptions.IgnoreCase)) return true;
            }
            foreach (Match match in WantMissingToRegex.Matches(text))
            {
                if (start < match.Index + match.Length && end > match.Index &&
                    ActivityNounPhraseRegex.IsMatch(text, match.Groups[2].Index) &&
                    Regex.IsMatch(suggestion, @"\bto\b", RegexOptions.IgnoreCase)) return true;
            }
            foreach (Match match in PluralQuantifierRegex.Matches(text))
                if (ChangesCompoundModifier(match.Groups[2])) return true;
            foreach (Match match in HowManySingularRegex.Matches(text))
                if (ChangesCompoundModifier(match.Groups[2])) return true;
            foreach (Match match in PossessiveSpeakingEnglishRegex.Matches(text))
            {
                Group gerund = match.Groups[2];
                string nextWord = ReadNextWordInSameClause(text, match.Index + match.Length);
                bool validGerund = IsValidPossessiveSpeakingEnglishGerund(text, match, nextWord);
                string participle = gerund.Value.Equals("writing", StringComparison.OrdinalIgnoreCase) ? "written" : "spoken";
                if (validGerund && start < gerund.Index + gerund.Length && end > gerund.Index &&
                    Regex.IsMatch(suggestion, @"\b" + participle + @"\b", RegexOptions.IgnoreCase)) return true;
            }
            return false;

            bool ChangesCompoundModifier(Group noun)
            {
                if (start >= noun.Index + noun.Length || end <= noun.Index ||
                    !CountableNounPlurals.TryGetValue(noun.Value, out string plural)) return false;
                return IsLikelyCompoundHeadNoun(ReadNextWordInSameClause(text, noun.Index + noun.Length)) &&
                    Regex.IsMatch(suggestion, @"\b" + Regex.Escape(plural) + @"\b", RegexOptions.IgnoreCase);
            }
        }

        private static bool IsPrecededByAuxiliaryOrTo(string text, int index)
        {
            if (index <= 0) return false;
            int end = index - 1;
            while (end >= 0 && char.IsWhiteSpace(text[end])) end--;
            if (end < 0) return false;
            int start = end;
            while (start > 0 && (char.IsLetter(text[start - 1]) || text[start - 1] == '\'')) start--;
            string prev = text.Substring(start, end - start + 1);
            return prev.Equals("did", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("does", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("do", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("will", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("would", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("can", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("could", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("should", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("must", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("may", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("to", StringComparison.OrdinalIgnoreCase);
        }

        private static readonly HashSet<string> SeasonOnCompoundFollowers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "vacation", "vacations", "break", "breaks", "holiday", "holidays",
            "day", "days", "morning", "afternoon", "evening", "night", "trip", "camp"
        };

        private static readonly HashSet<string> OrdinalDateWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "the", "first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth", "tenth",
            "eleventh", "twelfth", "thirteenth", "fourteenth", "fifteenth", "sixteenth", "seventeenth", "eighteenth",
            "nineteenth", "twentieth", "twenty-first", "twenty-second", "twenty-third", "twenty-fourth", "twenty-fifth",
            "twenty-sixth", "twenty-seventh", "twenty-eighth", "twenty-ninth", "thirtieth", "thirty-first"
        };

        private static readonly HashSet<string> PresentLinkingPastMarkerPreps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "since", "from", "about", "of", "like", "after", "until", "till"
        };

        private static readonly HashSet<string> PresentPerfectContinuationWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "been", "done", "gone", "seen", "known", "had", "made", "taken", "given", "written", "read",
            "met", "eaten", "drunk", "run", "come", "become", "begun", "broken", "chosen", "driven",
            "fallen", "felt", "found", "forgotten", "got", "gotten", "grown", "heard", "held", "kept",
            "left", "lost", "paid", "put", "said", "sent", "set", "shown", "slept", "spoken", "spent",
            "stood", "swum", "taught", "told", "thought", "understood", "worn", "won",
            "never", "ever", "already", "just", "always", "recently", "lately", "not"
        };

        private static bool ClauseRequiresPastSimple(string clause)
        {
            if (string.IsNullOrWhiteSpace(clause)) return false;
            MatchCollection matches = PastMarkerRegex.Matches(clause);
            if (matches.Count == 0) return false;
            foreach (Match m in matches)
            {
                string prev = ReadPreviousWord(clause, m.Index);
                if (prev.Length == 0 || !PresentLinkingPastMarkerPreps.Contains(prev))
                    return true;
            }
            return false;
        }

        private static bool IsLikelyPresentPerfectContinuation(string nextWord)
        {
            if (string.IsNullOrEmpty(nextWord)) return false;
            if (PresentPerfectContinuationWords.Contains(nextWord)) return true;
            return nextWord.Length > 3 &&
                   (nextWord.EndsWith("ed", StringComparison.OrdinalIgnoreCase) ||
                    nextWord.EndsWith("en", StringComparison.OrdinalIgnoreCase));
        }

        private static bool IsFollowedByDateOrDayNumber(string text, int startIndex)
        {
            int i = startIndex;
            while (i < text.Length && char.IsWhiteSpace(text[i]))
            {
                if (text[i] == '\n' || text[i] == '\r') return false;
                i++;
            }
            if (i >= text.Length) return false;
            if (char.IsDigit(text[i])) return true;
            string word = ReadNextWordInSameClause(text, startIndex);
            return word.Length > 0 && OrdinalDateWords.Contains(word);
        }

        private static string ReadPreviousWord(string text, int index)
        {
            if (index <= 0) return string.Empty;
            int end = index - 1;
            while (end >= 0 && char.IsWhiteSpace(text[end])) end--;
            if (end < 0 || !char.IsLetter(text[end])) return string.Empty;
            int start = end;
            while (start > 0 && char.IsLetter(text[start - 1])) start--;
            return text.Substring(start, end - start + 1);
        }

        private static bool IsPrecededByObjectTakingVerb(string text, int index)
        {
            if (index <= 0) return false;
            int end = index - 1;
            while (end >= 0 && char.IsWhiteSpace(text[end])) end--;
            if (end < 0) return false;
            int start = end;
            while (start > 0 && char.IsLetter(text[start - 1])) start--;
            string prev = text.Substring(start, end - start + 1);
            return prev.Equals("make", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("see", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("sees", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("saw", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("seen", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("makes", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("made", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("find", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("finds", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("found", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("keep", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("keeps", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("kept", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("call", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("calls", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("called", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("consider", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("leave", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("leaves", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("left", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("feel", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("wish", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("wishes", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("wished", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("give", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("gives", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("gave", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("send", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("sends", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("sent", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("show", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("shows", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("showed", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("bring", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("brings", StringComparison.OrdinalIgnoreCase) ||
                   prev.Equals("brought", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsWholePhrase(string text, int start, int length)
        {
            int end = start + length;
            bool leftBoundary = start == 0 || !char.IsLetterOrDigit(text[start - 1]);
            bool rightBoundary = end == text.Length || !char.IsLetterOrDigit(text[end]);
            return leftBoundary && rightBoundary;
        }

        private static string PreserveInitialCase(string source, string suggestion)
        {
            if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(suggestion)) return suggestion;
            if (!char.IsUpper(source[0])) return suggestion;
            return char.ToUpperInvariant(suggestion[0]) + suggestion.Substring(1);
        }

        private static string ExtractSubjectFromBePrefix(string prefix, out bool isThirdSingular, out bool isPastTense)
        {
            string trimmed = (prefix ?? string.Empty).Trim();
            int splitIdx = trimmed.IndexOfAny(new[] { ' ', '\t', '\'' });
            string subject = splitIdx > 0 ? trimmed.Substring(0, splitIdx) : trimmed;
            string bePart = splitIdx > 0 ? trimmed.Substring(splitIdx + 1).Trim() : string.Empty;
            isThirdSingular = subject.Equals("he", StringComparison.OrdinalIgnoreCase) ||
                              subject.Equals("she", StringComparison.OrdinalIgnoreCase) ||
                              subject.Equals("it", StringComparison.OrdinalIgnoreCase) ||
                              subject.Equals("who", StringComparison.OrdinalIgnoreCase) ||
                              subject.Equals("what", StringComparison.OrdinalIgnoreCase);
            isPastTense = bePart.Equals("was", StringComparison.OrdinalIgnoreCase) ||
                          bePart.Equals("were", StringComparison.OrdinalIgnoreCase);
            return subject;
        }

        private static string PreserveCase(string originalWord, string replacementWord)
        {
            if (string.IsNullOrEmpty(originalWord) || string.IsNullOrEmpty(replacementWord)) return replacementWord;
            int letters = 0;
            bool allUpper = true;
            foreach (char character in originalWord)
            {
                if (!char.IsLetter(character)) continue;
                letters++;
                if (!char.IsUpper(character)) allUpper = false;
            }
            if (letters > 1 && allUpper) return replacementWord.ToUpperInvariant();
            if (char.IsUpper(originalWord[0]))
                return char.ToUpperInvariant(replacementWord[0]) + replacementWord.Substring(1);
            return replacementWord;
        }

        private sealed class PhraseRule
        {
            public string Source { get; }
            public string Suggestion { get; }
            public string Category { get; }
            public string Explanation { get; }

            public PhraseRule(string source, string suggestion, string category, string explanation)
            {
                Source = source;
                Suggestion = suggestion;
                Category = category;
                Explanation = explanation;
            }
        }
    }
}
