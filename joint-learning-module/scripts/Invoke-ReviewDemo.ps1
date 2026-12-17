#Requires -Version 7.4
using namespace System.Net.Http
using namespace System.Net.Http.Headers
using namespace System.Security.Cryptography

[CmdletBinding()]
param(
    [Parameter(Mandatory)][uri]$BaseUrl,
    [Parameter(Mandatory)][hashtable]$Tokens,
    [Parameter(Mandatory, ParameterSetName = 'Run')][string]$PdfPath,
    [Parameter(Mandatory, ParameterSetName = 'Verify')][psobject]$Receipt
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (!$BaseUrl.IsAbsoluteUri -or $BaseUrl.Scheme -notin 'http', 'https' -or
    $BaseUrl.Host -notin 'localhost', '127.0.0.1', '[::1]' -or $BaseUrl.UserInfo -or
    $BaseUrl.PathAndQuery -ne '/' -or $BaseUrl.Fragment) {
    throw 'Укажите только адрес локального API, например http://127.0.0.1:5042.'
}

function Invoke-DemoApi {
    param([string]$User, [string]$Path, [string]$Method = 'GET', [hashtable]$Body)
    if (!$Tokens[$User]) { throw "Нет сессии $User." }
    $request = [HttpRequestMessage]::new([HttpMethod]::new($Method), "api/v1/$Path")
    $response = $null
    try {
        $request.Headers.Authorization = [AuthenticationHeaderValue]::new('Bearer', $Tokens[$User])
        if ($Path.EndsWith('/artifacts')) {
            $request.Content = [MultipartFormDataContent]::new()
            $file = [ByteArrayContent]::new($pdf)
            $file.Headers.ContentType = [MediaTypeHeaderValue]::new('application/pdf')
            $request.Content.Add($file, 'file', 'report.pdf')
        } elseif ($Body) {
            $json = ConvertTo-Json -InputObject $Body -Depth 8 -Compress
            $request.Content = [StringContent]::new($json, [Text.Encoding]::UTF8, 'application/json')
        }
        if ($Path.EndsWith('/versions')) {
            $request.Headers.Add('Idempotency-Key', [guid]::NewGuid().ToString())
        }
        $response = $client.Send($request)
        if (!$response.IsSuccessStatusCode) {
            throw "$Method $Path — HTTP $([int]$response.StatusCode). Проверьте сессию $User и состояние цикла."
        }
        if ($Path.EndsWith('/file')) {
            if ($response.Content.Headers.ContentType.MediaType -ne 'application/pdf') { throw 'Ожидался PDF.' }
            $bytes = $response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult()
            return [Convert]::ToHexString([SHA256]::HashData($bytes))
        }
        return ConvertFrom-Json -InputObject $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
    } finally {
        if ($response) { $response.Dispose() }
        $request.Dispose()
    }
}

function Invoke-DemoTransition {
    param([string]$Action, [string]$Route)
    $ready = Invoke-DemoApi teacher "$cyclePath/readiness?action=$Action"
    if (!$ready.canProceed) { throw "Переход $Action заблокирован. Проверьте readiness в Scalar." }
    return Invoke-DemoApi teacher "$cyclePath/$Route" POST @{ expectedVersion = $ready.cycle.version }
}

$handler = [HttpClientHandler]::new()
$handler.AllowAutoRedirect = $false
$handler.UseProxy = $false
$client = [HttpClient]::new($handler)
$client.BaseAddress = $BaseUrl
try {
    if ($PSCmdlet.ParameterSetName -eq 'Run') {
        $source = Get-Item -LiteralPath $PdfPath
        if ($source.Extension -ne '.pdf' -or $source.Length -gt 20MB) { throw 'Выберите PDF до 20 МиБ.' }
        $pdf = [IO.File]::ReadAllBytes($source.FullName)
        if ($pdf.Length -lt 5 -or [Text.Encoding]::ASCII.GetString($pdf, 0, 5) -ne '%PDF-') {
            throw 'У файла нет сигнатуры PDF.'
        }
        $hash = [Convert]::ToHexString([SHA256]::HashData($pdf))
        $assignment = 'assignments/00000000-0000-4000-8000-000000000003'
        $card = Invoke-DemoApi teacher $assignment
        if ($card.cycle -or 'createCycle' -notin $card.allowedActions) {
            throw 'Нужна чистая демобаза с доступным заданием 03. Текущий цикл не изменён.'
        }
        $teams = @(
            @{ name = 'Орбита'; coordinator = 'mila'; reviewer = 'vera' }
            @{ name = 'Вектор'; coordinator = 'ivan'; reviewer = 'oleg' }
        )
        $entries = foreach ($team in $teams) {
            $authors = $card.teams | Where-Object name -EQ $team.name
            $coordinator = Invoke-DemoApi $team.coordinator me
            $reviewer = Invoke-DemoApi $team.reviewer me
            @{
                teamId = $authors.id
                coordinatorId = $coordinator.user.id
                reviewerId = $reviewer.user.id
                reason = 'Взаимная проверка'
            }
        }
        $now = [DateTimeOffset]::UtcNow
        $draft = Invoke-DemoApi teacher "$assignment/cycles" POST @{
            deadlines = @{
                submissionDueAt = $now.AddDays(1).ToString('o')
                reviewDueAt = $now.AddDays(2).ToString('o')
                reworkDueAt = $now.AddDays(3).ToString('o')
            }
            criteria = @(@{ position = 1; title = 'Обоснованность выводов' })
        }
        $cyclePath = "cycles/$($draft.cycle.id)"
        $null = Invoke-DemoApi teacher "$cyclePath/entries" PUT @{
            expectedVersion = $draft.cycle.version
            entries = $entries
        }
        $started = Invoke-DemoTransition start start
        $versions = foreach ($team in $teams) {
            $entry = $started.entries | Where-Object { $_.team.name -eq $team.name }
            $work = "entries/$($entry.id)"
            $upload = Invoke-DemoApi $team.coordinator "$work/artifacts" POST
            $status = Invoke-DemoApi $team.coordinator "artifacts/$($upload.id)"
            if ($status.state -ne 'ready') { throw "PDF имеет статус $($status.state). Проверьте Poppler и файл." }
            $submitted = Invoke-DemoApi $team.coordinator "$work/versions" POST @{
                expectedVersion = $entry.version
                artifactId = $upload.id
            }
            [pscustomobject]@{ EntryId = $entry.id; VersionId = $submitted.versions[0].id; Sha256 = $hash }
        }
        $review = Invoke-DemoTransition openReview open-review
        foreach ($team in $teams) {
            $entry = $review.entries | Where-Object { $_.team.name -eq $team.name }
            $work = "entries/$($entry.id)/review"
            $check = Invoke-DemoApi $team.reviewer $work
            $null = Invoke-DemoApi $team.reviewer "$work/complete" POST @{
                expectedVersion = $check.entry.version
                noRemarks = $true
            }
        }
        $null = Invoke-DemoTransition openRework open-rework
        $null = Invoke-DemoTransition close close
        $Receipt = [pscustomobject]@{ CycleId = $draft.cycle.id; Versions = $versions }
    }

    $result = Invoke-DemoApi teacher "cycles/$([guid]$Receipt.CycleId)/result"
    if ($result.cycle.id -ne $Receipt.CycleId -or $result.cycle.state -ne 'completed' -or
        $result.counts.submitted -ne 2 -or $result.entries.Count -ne 2 -or
        $result.counts.reviewsCompleted -ne 2 -or $result.counts.remarks -ne 0 -or
        $Receipt.Versions.Count -ne 2 -or $Receipt.Versions[0].EntryId -eq $Receipt.Versions[1].EntryId) {
        throw 'Ожидались две сданные работы и две завершённые рецензии без замечаний.'
    }
    $verified = foreach ($item in $Receipt.Versions) {
        $entry = $result.entries | Where-Object id -EQ $item.EntryId
        $actual = Invoke-DemoApi teacher "versions/$([guid]$item.VersionId)/file"
        if ($entry.reviewVersionId -ne $item.VersionId -or $actual -ne $item.Sha256) {
            throw "ID версии или SHA-256 не совпадает для работы $($item.EntryId)."
        }
        [pscustomobject]@{ EntryId = $entry.id; VersionId = $entry.reviewVersionId; Sha256 = $actual }
    }
    [pscustomobject]@{ CycleId = $result.cycle.id; Versions = $verified }
} finally {
    $client.Dispose()
}
