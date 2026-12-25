[CmdletBinding()]
param(
    [string]$TutorDirectory = '.build/grammar-models/Gemma/Tutor',
    [string]$HostPath = 'Whiteboard.App/bin/Debug/net48/TutorHost/ClassroomAi.ConsoleHost.exe',
    [string]$ReportPath = '.build/gemma-host-audit.csv'
)

$ErrorActionPreference = 'Stop'
# Each row contains the student utterance, expected correction (empty for valid
# English), and preceding tutor question. Both groups require exact matches.
$cases = @(
    @('There are a thousand fans at the stadium.','','How many people are there?'),
    @('My sister needs dance shoes.','','What does she need for practice?'),
    @('We meet on July 10.','','When is your next meeting?'),
    @('He bought three apple pies.','','What did he buy?'),
    @('I have lived here since last summer.','','How long have you lived here?'),
    @('We missed the bus because the rain was heavy.','','Why were you late?'),
    @('The evidence suggests that he works here.','','What do we know about him?'),
    @('They are used to carry books.','','What are these bags used for?'),
    @('The concert starts on November.','The concert starts in November.','When does the concert start?'),
    @('We need buy two maps.','We need to buy two maps.','What do we need to do?'),
    @('There are an elephant near the river.','There is an elephant near the river.','What can you see?'),
    @('He can sings and she can dances.','He can sing and she can dance.','What can your friends do?'),
    @('My parents goes to work by bus.','My parents go to work by bus.','How do they travel?'),
    @('She did not saw the bird.','She did not see the bird.','Did she see it?'),
    @('The trip was canceled because the snow.','The trip was canceled because of the snow.','Why was the trip canceled?'),
    @('I bought three notebook yesterday.','I bought three notebooks yesterday.','What did you buy?')
)

$exe = (Resolve-Path -LiteralPath $HostPath).Path
$directory = (Resolve-Path -LiteralPath $TutorDirectory).Path
$report = [IO.Path]::GetFullPath($ReportPath)
if ([IO.Path]::GetExtension($report) -ne '.csv') { throw 'The report path must end with .csv.' }
[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($report)) | Out-Null
$start = [Diagnostics.ProcessStartInfo]::new($exe, ('--tutor "' + $directory + '" --no-translator'))
$start.UseShellExecute = $false
$start.CreateNoWindow = $true
$start.RedirectStandardInput = $true
$start.RedirectStandardOutput = $true
$start.RedirectStandardError = $true
$start.StandardOutputEncoding = [Text.UTF8Encoding]::new($false)

function Invoke-GrammarWorker([hashtable]$Message) {
    $utf8Input.WriteLine((ConvertTo-Json -InputObject $Message -Compress))
    $utf8Input.WriteLine('done')
    $utf8Input.Flush()
    $line = $worker.StandardOutput.ReadLineAsync()
    if (!$line.Wait(240000)) { throw 'TutorHost did not respond within four minutes.' }
    if (!$line.Result) { throw 'TutorHost closed the response stream.' }
    $response = ConvertFrom-Json -InputObject $line.Result
    if ($response.Error -or $response.Canceled) { throw "TutorHost request failed. $($response.Error)" }
    return $response
}

$worker = [Diagnostics.Process]::Start($start)
$utf8Input = [System.IO.StreamWriter]::new($worker.StandardInput.BaseStream, [Text.UTF8Encoding]::new($false))
$diagnostics = $worker.StandardError.ReadToEndAsync()
try {
    $warmup = Invoke-GrammarWorker @{ WarmUp = $true }
    if (!$warmup.Ready) { throw 'TutorHost warmup failed.' }
    $probe = Invoke-GrammarWorker @{ ProbeGrammarLogit = 'She are ready.' }
    if (!$probe.TopToken) { throw 'No grammar verdict token from the model.' }
    $records = @()
    foreach ($case in $cases) {
        $request = @{
            OriginalText = $case[0]
            ConversationContext = $case[2]
            SessionId = [guid]::NewGuid()
            TurnId = [guid]::NewGuid()
        }
        $timer = [Diagnostics.Stopwatch]::StartNew()
        $result = Invoke-GrammarWorker $request
        $timer.Stop()
        if ($null -eq $result.Corrections) { throw 'Missing corrections array.' }
        $actual = $case[0]
        $expected = if ($case[1]) { $case[1] } else { $case[0] }
        $limit = $actual.Length
        foreach ($fix in $result.Corrections | Sort-Object StartIndex -Descending) {
            if ($fix.StartIndex -lt 0 -or $fix.Length -le 0 -or $fix.StartIndex + $fix.Length -gt $limit -or
                $actual.Substring($fix.StartIndex, $fix.Length) -cne $fix.OriginalFragment) {
                throw "Mismatched correction range for $($case[0])"
            }
            $limit = $fix.StartIndex
            $actual = $actual.Remove($fix.StartIndex, $fix.Length).Insert($fix.StartIndex, $fix.SuggestedFragment)
        }
        $records += [pscustomobject]@{
            Source = $case[0]
            Context = $case[2]
            Expected = $expected
            Actual = $actual
            Pass = ($actual -ceq $expected -and ($case[1] -or $result.Corrections.Count -eq 0))
            ElapsedMs = $timer.ElapsedMilliseconds
        }
        $records | Export-Csv -LiteralPath $report -NoTypeInformation -Encoding UTF8
    }
    $records | Format-Table Source, Actual, Pass, ElapsedMs -Wrap
    if ($records.Count -ne $cases.Count -or @($records | Where-Object { !$_.Pass }).Count) {
        throw "Review grammar failures in $report"
    }
}
finally {
    if ($null -ne $utf8Input) { $utf8Input.Dispose() }
    else { $worker.StandardInput.Close() }
    if (!$worker.WaitForExit(25000)) { $worker.Kill() }
    [IO.File]::WriteAllText([IO.Path]::ChangeExtension($report, '.log'), $diagnostics.Result)
    $worker.Dispose()
}
