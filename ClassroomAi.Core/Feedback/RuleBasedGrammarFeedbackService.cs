using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ClassroomAi.Core.Feedback
{
    /// <summary>
    /// Fast offline K12 grammar checker focused on the three most common student error types:
    /// singular/plural (单复数), verb tense &amp; agreement (时态/主谓一致), and prepositions (介词).
    /// Serves both as a reliable offline fallback and as a safety net merged with LLM grammar review.
    /// </summary>
    public sealed class RuleBasedGrammarFeedbackService : IGrammarFeedbackService
    {
        private static readonly Dictionary<string, string> CountableNounPlurals =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["apple"] = "apples", ["banana"] = "bananas", ["orange"] = "oranges", ["pear"] = "pears",
                ["egg"] = "eggs", ["cake"] = "cakes", ["cookie"] = "cookies", ["sandwich"] = "sandwiches",
                ["hamburger"] = "hamburgers", ["tomato"] = "tomatoes", ["potato"] = "potatoes",
                ["book"] = "books", ["pen"] = "pens", ["pencil"] = "pencils", ["eraser"] = "erasers",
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
                ["hat"] = "hats", ["shirt"] = "shirts", ["dress"] = "dresses", ["mouse"] = "mice"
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
                ["wanted"] = "want", ["worked"] = "work"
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

        private static readonly Dictionary<string, string> ThirdPersonToBaseVerbs =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["goes"] = "go", ["does"] = "do", ["has"] = "have", ["likes"] = "like",
                ["loves"] = "love", ["wants"] = "want", ["needs"] = "need", ["plays"] = "play",
                ["eats"] = "eat", ["drinks"] = "drink", ["lives"] = "live", ["works"] = "work",
                ["studies"] = "study", ["watches"] = "watch", ["reads"] = "read", ["writes"] = "write",
                ["speaks"] = "speak", ["listens"] = "listen", ["comes"] = "come"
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

        private static readonly Regex IrregularTypoRegex = new Regex(
            @"\b(childs|foots|tooths|mouses|mans|womans|sheeps|homeworks|informations|advices)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex ArticleVowelRegex = new Regex(
            @"\ba\s+(apple|orange|egg|elephant|umbrella|hour|eraser|animal|idea|English|interesting|exciting|old)\b",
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
            @"\b(did(?:\s+not|n't)?(?:\s+(?:I|you|he|she|it|we|they))?)\s+([a-zA-Z]+)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex DoesThirdPersonRegex = new Regex(
            @"\b(does(?:\s+not|n't)?(?:\s+(?:he|she|it))?)\s+([a-zA-Z]+)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex BeBaseVerbRegex = new Regex(
            @"\b(I\s+am|I'm|I\s+was|he\s+is|he's|he\s+was|she\s+is|she's|she\s+was|it\s+is|it's|it\s+was|we\s+are|we're|we\s+were|you\s+are|you're|you\s+were|they\s+are|they're|they\s+were|what\s+is|what's|what\s+was|who\s+is|who's|who\s+was)\s+([a-zA-Z]+)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex AnyBePureVerbRegex = new Regex(
            @"\b(am|is|are|was|were)\s+([a-zA-Z]+)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex DayPrepositionRegex = new Regex(
            @"\b(in|at)\s+((?:Monday|Tuesday|Wednesday|Thursday|Friday|Saturday|Sunday)s?)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex MonthSeasonPrepositionRegex = new Regex(
            @"\b(on|at)\s+(January|February|March|April|May|June|July|August|September|October|November|December|spring|summer|autumn|fall|winter)\b",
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

        private static readonly Regex PlaySportTheRegex = new Regex(
            @"\b(play|plays|played|playing)\s+the\s+(basketball|football|soccer|tennis|badminton|volleyball|baseball|ping-pong|chess)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex PlayInstrumentMissingTheRegex = new Regex(
            @"\b(play|plays|played|playing)\s+(piano|violin|guitar|drum|drums|flute)\b",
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
            "book", "books", "ticket", "tickets", "shoe", "shoes", "clothes", "paper", "papers"
        };

        private static readonly HashSet<string> BeVerbNounFollowUps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "time", "clothes", "room", "day", "days", "place", "area", "book", "books", "hour", "hours"
        };

        private static readonly Regex GoodBadInSkillRegex = new Regex(
            @"\b(good|bad)\s+in\s+(English|math|maths|Chinese|music|art|science|history|geography|physics|chemistry|biology|PE|sports?|basketball|football|soccer|tennis|badminton|ping-pong|volleyball|baseball|chess|games|computers?|coding|programming|swimming|singing|dancing|drawing|painting|reading|writing|cooking|running|playing|speaking|listening|studying|jumping|skating|skiing|riding|driving|fishing|climbing|acting|making|solving|learning|teaching)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex ThereIsPluralRegex = new Regex(
            @"\b(There)\s+(is)\s+(two|three|four|five|six|seven|eight|nine|ten|many|some|several|few|lots\s+of|a\s+lot\s+of|[2-9]\d*)\s+([a-zA-Z]+)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex ThereAreSingularRegex = new Regex(
            @"\b(There)\s+(are)\s+(a|an)\s+([a-zA-Z]+)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex ModalNonBaseVerbRegex = new Regex(
            @"\b(can|could|should|must|will|would|may|might)\s+([a-zA-Z]+)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex WantMissingToRegex = new Regex(
            @"\b(want|wants|wanted|need|needs|needed|hope|hopes)\s+(go|eat|play|buy|see|visit|learn|read|drink|sleep|swim|watch|sing|dance|draw|write|study|be|have|make|get|come|try|help)\b",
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
            @"\bmore\s+(bigger|smaller|better|worse|faster|slower|taller|shorter|older|younger|longer|easier|harder|happier|nicer|warmer|colder|stronger|higher)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex ThirdPersonDontRegex = new Regex(
            @"\b(he|she|it)\s+(don't|do\s+not)(?:\s+([a-zA-Z]+))?\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex PluralDoesntRegex = new Regex(
            @"\b(I|you|we|they)\s+(doesn't|does\s+not)(?:\s+([a-zA-Z]+))?\b",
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
                CheckSingularPlural(text, corrections);
                CheckTenseAndAgreement(text, corrections);
                CheckPrepositions(text, corrections);
                CheckK12SyntaxAndCollocations(text, corrections);
            }

            IReadOnlyList<GrammarCorrection> valid = GrammarCorrectionValidator.KeepMatchingRanges(text, corrections);
            string corrected = GrammarCorrectionValidator.Apply(text, valid);
            stopwatch.Stop();
            return Task.FromResult(new GrammarFeedbackResult(request, valid, corrected, stopwatch.Elapsed));
        }

        private static void CheckSingularPlural(string text, List<GrammarCorrection> corrections)
        {
            foreach (Match match in PluralQuantifierRegex.Matches(text))
            {
                string quantifier = match.Groups[1].Value;
                string noun = match.Groups[2].Value;
                string nextWord = ReadNextWordInSameClause(text, match.Index + match.Length);
                if (quantifier.Equals("both", StringComparison.OrdinalIgnoreCase) &&
                    nextWord.Equals("and", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (nextWord.Length > 0 && IsLikelyCompoundHeadNoun(nextWord))
                    continue;

                if (CountableNounPlurals.TryGetValue(noun, out string plural))
                {
                    string suggested = quantifier + " " + PreserveCase(noun, plural);
                    corrections.Add(new GrammarCorrection(
                        match.Index,
                        match.Length,
                        match.Value,
                        suggested,
                        "单复数",
                        $"数量词「{quantifier}」后面的可数名词「{noun}」需用复数形式 {plural}。"));
                }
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

        private static void CheckK12SyntaxAndCollocations(string text, List<GrammarCorrection> corrections)
        {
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
                bool looksPluralNoun =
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
                    noun.Equals("mice", StringComparison.OrdinalIgnoreCase);
                if (ambiguousQuantifier && !looksPluralNoun) continue;

                int isStart = m.Groups[2].Index;
                corrections.Add(new GrammarCorrection(
                    isStart, m.Groups[2].Length, m.Groups[2].Value, "are",
                    "主谓一致", "there be 句型遵循就近原则，后面是复数名词时应使用 there are。"));
            }

            // 2. there are + a/an singular -> there is
            foreach (Match m in ThereAreSingularRegex.Matches(text))
            {
                string noun = m.Groups[4].Value;
                if (noun.Equals("lot", StringComparison.OrdinalIgnoreCase) ||
                    noun.Equals("few", StringComparison.OrdinalIgnoreCase) ||
                    noun.Equals("number", StringComparison.OrdinalIgnoreCase))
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
                    if (string.Equals(verb, "had", StringComparison.OrdinalIgnoreCase)) continue;
                    corrections.Add(new GrammarCorrection(
                        m.Groups[2].Index, m.Groups[2].Length, verb, PreserveCase(verb, baseFrom3rd),
                        "时态", $"情态动词「{modal}」后面必须接动词原形 {baseFrom3rd}。"));
                }
            }

            // 4. want/need/hope + base verb missing "to"
            foreach (Match m in WantMissingToRegex.Matches(text))
            {
                string head = m.Groups[1].Value;
                string verb = m.Groups[2].Value;
                corrections.Add(new GrammarCorrection(
                    m.Index, m.Length, m.Value, $"{head} to {verb}",
                    "动词搭配", $"「{head}」后面接动词表示“想要/需要做某事”时，需要加不定式 to（{head} to {verb}）。"));
            }

            // 5. how many + singular countable noun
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
                if (!string.IsNullOrEmpty(nextVerb) && ThirdPersonToBaseVerbs.TryGetValue(nextVerb, out string baseVerb))
                {
                    corrections.Add(new GrammarCorrection(
                        m.Index, m.Length, m.Value, $"{subj} {fixedAux} {baseVerb}",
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
                if (!string.IsNullOrEmpty(nextVerb) && ThirdPersonToBaseVerbs.TryGetValue(nextVerb, out string baseVerb))
                {
                    corrections.Add(new GrammarCorrection(
                        m.Index, m.Length, m.Value, $"{subj} {fixedAux} {baseVerb}",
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

            // 11. Missing linking verb 'be' before degree adverb + adjective: "I very happy today." -> "I am very happy today."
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

        private static void CheckTenseAndAgreement(string text, List<GrammarCorrection> corrections)
        {
            foreach (Match match in DidPastVerbRegex.Matches(text))
            {
                string prefix = match.Groups[1].Value;
                string verb = match.Groups[2].Value;
                if (PastToBaseVerbs.TryGetValue(verb, out string baseVerb))
                {
                    corrections.Add(new GrammarCorrection(
                        match.Index,
                        match.Length,
                        match.Value,
                        prefix + " " + baseVerb,
                        "时态",
                        $"助动词 did/didn't 后面的实义动词要还原为原形 {baseVerb}。"));
                }
            }

            foreach (Match match in DoesThirdPersonRegex.Matches(text))
            {
                string prefix = match.Groups[1].Value;
                string verb = match.Groups[2].Value;
                if (ThirdPersonToBaseVerbs.TryGetValue(verb, out string baseVerb))
                {
                    corrections.Add(new GrammarCorrection(
                        match.Index,
                        match.Length,
                        match.Value,
                        prefix + " " + baseVerb,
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
                if (nextWord.Length > 0 && BeVerbNounFollowUps.Contains(nextWord))
                    continue;
                corrections.Add(new GrammarCorrection(
                    match.Index,
                    match.Length,
                    match.Value,
                    beVerb + " " + ingVerb,
                    "时态",
                    $"be 动词「{beVerb.ToLowerInvariant()}」后不能接动词原形「{verb.ToLowerInvariant()}」，应改为进行时「{beVerb.ToLowerInvariant()} {ingVerb}」。"));
            }

            // Check subject-verb agreement & past tense per clause so a past marker in one
            // sentence/clause (e.g. "I go to the park yesterday.") never bleeds into another
            // ("She is good at English.").
            foreach (Match match in SubjectVerbRegex.Matches(text))
            {
                string subject = match.Groups[1].Value;
                string verb = match.Groups[2].Value;

                // Avoid triggering after modal/auxiliary verbs like "will go", "can go", "to go", "did I go".
                if (IsPrecededByAuxiliaryOrTo(text, match.Index))
                    continue;

                string clause = ExtractLocalClause(text, match.Index);
                bool clauseHasPastMarker = PastMarkerRegex.IsMatch(clause);

                if (clauseHasPastMarker)
                {
                    if (PastTenseVerbs.TryGetValue(verb, out string past))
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

        private static void CheckPrepositions(string text, List<GrammarCorrection> corrections)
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

            foreach (Match match in MonthSeasonPrepositionRegex.Matches(text))
            {
                string unit = match.Groups[2].Value;
                corrections.Add(new GrammarCorrection(
                    match.Index,
                    match.Length,
                    match.Value,
                    PreserveInitialCase(match.Value, "in " + unit),
                    "介词",
                    $"月份或季节「{unit}」前的时间介词应使用 in。"));
            }

            foreach (Match match in PartOfDayPrepositionRegex.Matches(text))
            {
                string part = match.Groups[2].Value;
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
                string verb = match.Groups[1].Value;
                string instrument = match.Groups[2].Value;
                corrections.Add(new GrammarCorrection(
                    match.Index,
                    match.Length,
                    match.Value,
                    verb + " the " + instrument,
                    "冠词",
                    $"演奏西洋乐器「{instrument}」前面通常要加定冠词 the。"));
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
            if (CompoundHeadNouns.Contains(word)) return true;
            foreach (string plural in CountableNounPlurals.Values)
            {
                if (plural.Equals(word, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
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
                   prev.Equals("feel", StringComparison.OrdinalIgnoreCase);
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
