param([string]$RuntimeRoot)
$ErrorActionPreference = 'Stop'
$projectRoot = $PSScriptRoot
$buildId = [Guid]::NewGuid().ToString('N')
$buildRoot = Join-Path $projectRoot ('artifacts\standalone-' + $buildId)
$buildVariables = @{
    DOTNET_CLI_HOME = (Join-Path $projectRoot 'artifacts\dotnet-home')
    APPDATA = (Join-Path $projectRoot 'artifacts\profile\roaming')
    LOCALAPPDATA = (Join-Path $projectRoot 'artifacts\profile\local')
    NUGET_PACKAGES = (Join-Path $projectRoot 'artifacts\packages')
    DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
    DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = 'true'
    DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
    MSBuildEnableWorkloadResolver = 'false'
    MSBUILDDISABLENODEREUSE = '1'
    DOTNET_CLI_USE_MSBUILD_SERVER = '0'
}
$previousVariables = @{}
function Confirm-WorkspacePath([string]$Candidate) {
    $prefix = [IO.Path]::GetFullPath($projectRoot).TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
    $absolute = [IO.Path]::GetFullPath($Candidate)
    if (-not $absolute.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) { throw ('Путь выходит за пределы проекта: ' + $absolute) }
    return $absolute
}
function Get-PeMachine([string]$File) {
    $reader = [IO.BinaryReader]::new([IO.File]::OpenRead($File))
    try {
        if ($reader.ReadUInt16() -ne 0x5A4D) { throw ('Не найден заголовок EXE/DLL: ' + $File) }
        $reader.BaseStream.Position = 0x3C
        $peOffset = $reader.ReadInt32()
        $reader.BaseStream.Position = $peOffset
        if ($reader.ReadUInt32() -ne 0x4550) { throw ('Некорректный PE: ' + $File) }
        return $reader.ReadUInt16()
    } finally { $reader.Dispose() }
}
try {
    foreach ($variableName in $buildVariables.Keys) {
        $previousVariables[$variableName] = [Environment]::GetEnvironmentVariable($variableName, 'Process')
        [Environment]::SetEnvironmentVariable($variableName, $buildVariables[$variableName], 'Process')
    }
    if (-not [OperatingSystem]::IsWindows() -or -not [Environment]::Is64BitProcess) { throw 'Для сборки нужен Windows и 64-разрядный PowerShell.' }
    New-Item -ItemType Directory -Path $buildRoot,$buildVariables.APPDATA,$buildVariables.LOCALAPPDATA,(Join-Path $projectRoot 'dist') -Force | Out-Null
    $dotnetExecutable = (Get-Command dotnet -CommandType Application).Source
    if ((Get-PeMachine $dotnetExecutable) -ne 0x8664) { throw 'Выбранный dotnet.exe должен быть x64.' }
    $runtimeSource = if ($RuntimeRoot) { (Resolve-Path -LiteralPath $RuntimeRoot).Path } else { Split-Path -Path $dotnetExecutable -Parent }
    if ((Get-PeMachine (Join-Path $runtimeSource 'dotnet.exe')) -ne 0x8664) { throw 'Вложенный dotnet.exe должен быть x64.' }
    $coreSource = Join-Path $runtimeSource 'shared\Microsoft.NETCore.App'
    $desktopSource = Join-Path $runtimeSource 'shared\Microsoft.WindowsDesktop.App'
    $runtimeVersion = Get-ChildItem -LiteralPath $coreSource -Directory |
        Where-Object { $_.Name -match '^10\.0\.\d+$' -and (Test-Path -LiteralPath (Join-Path $desktopSource $_.Name)) -and (Test-Path -LiteralPath (Join-Path $runtimeSource ('host\fxr\' + $_.Name + '\hostfxr.dll'))) } |
        Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1 -ExpandProperty Name
    if (-not $runtimeVersion) { throw ('Не найдены совпадающие .NET 10 Runtime, Desktop Runtime и hostfxr в ' + $runtimeSource) }
    [xml]$definition = [IO.File]::ReadAllText((Join-Path $projectRoot 'Screenshots.csproj'))
    $appVersion = [string]$definition.Project.PropertyGroup.Version
    $packageName = 'Screenshots-' + $appVersion + '-Standalone-win-x64'
    $packageFolder = 'Screenshots-' + $appVersion
    $publishStaging = Join-Path $buildRoot $packageFolder
    # Official app-relative runtime discovery: no global or environment-variable fallback.
    # https://learn.microsoft.com/dotnet/core/deploying/#configure-net-install-search-behavior
    dotnet publish (Join-Path $projectRoot 'Screenshots.csproj') -c Release --self-contained false --nologo -p:UseSharedCompilation=false -nr:false --configfile (Join-Path $projectRoot 'NuGet.Config') -p:AppHostDotNetSearch=AppRelative -p:AppHostRelativeDotNet=runtime -o $publishStaging
    if ($LASTEXITCODE -ne 0) { throw 'Не удалось собрать автономный EXE.' }
    $privateRuntime = Join-Path $publishStaging 'runtime'
    $fxrDestination = Join-Path $privateRuntime 'host\fxr'
    $sharedDestination = Join-Path $privateRuntime 'shared'
    New-Item -ItemType Directory -Path $fxrDestination,$sharedDestination -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $runtimeSource ('host\fxr\' + $runtimeVersion)) -Destination $fxrDestination -Recurse
    foreach ($framework in @('Microsoft.NETCore.App','Microsoft.WindowsDesktop.App')) {
        $frameworkDestination = Join-Path $sharedDestination $framework
        New-Item -ItemType Directory -Path $frameworkDestination -Force | Out-Null
        Copy-Item -LiteralPath (Join-Path $runtimeSource ('shared\' + $framework + '\' + $runtimeVersion)) -Destination $frameworkDestination -Recurse
    }
    foreach ($runtimeFile in @('dotnet.exe','LICENSE.txt','ThirdPartyNotices.txt')) {
        Copy-Item -LiteralPath (Join-Path $runtimeSource $runtimeFile) -Destination $privateRuntime
    }
    if ((Get-PeMachine (Join-Path $publishStaging 'Screenshots.exe')) -ne 0x8664 -or (Get-PeMachine (Join-Path $privateRuntime ('shared\Microsoft.NETCore.App\' + $runtimeVersion + '\coreclr.dll'))) -ne 0x8664) { throw 'Архитектура приложения или вложенного .NET отличается от x64.' }
    Copy-Item -LiteralPath (Join-Path $projectRoot 'Screenshots.portable.json') -Destination $publishStaging
    Copy-Item -LiteralPath (Join-Path $projectRoot 'README.md') -Destination $publishStaging
    Copy-Item -LiteralPath (Join-Path $projectRoot 'Docs\THIRD-PARTY-LICENSES.md') -Destination (Join-Path $publishStaging 'THIRD-PARTY-LICENSES.md') -Force
    foreach ($notice in @('LICENSE','THIRD-PARTY-TERMS.txt')) { Copy-Item -LiteralPath (Join-Path $projectRoot $notice) -Destination $publishStaging -Force }
    $startInstructions = @"
Скриншоты $appVersion — автономная сборка для Windows x64

1. Полностью распакуйте папку из архива в удобное место.
2. Запустите Screenshots.exe.

.NET включён в runtime, OCR и пять языков (RU/EN/ES/FR/DE) — в ocr.
Устанавливать .NET, Tesseract или языковые пакеты Windows не нужно.
Для запуска и редактирования интернет не требуется. Не переносите EXE отдельно:
Все файлы и папки runtime и ocr должны оставаться вместе. Эта версия для Windows x64.

Если старая версия уже работает, завершите её через «Выйти» в меню трея.
«+» справа от вкладок или Ctrl+N — белый холст для эскиза. Кнопка «Холст» меняет его границы.
Ctrl+V / «Вставить» — изображение из буфера; Ctrl+O — открыть файл.
T — печатать прямо на холсте; Ctrl+Enter — готово, Esc — отмена ввода.
D — блок процесса. Тяните круглый порт к другому блоку для связи.
Цвет, форма, стили, точный размер и слои находятся в верхней строке.
Щелчок выбирает объект, протягивание рисует текущим инструментом.
Протягивание по уже выделенному объекту перемещает его. Инструмент остаётся активным.
Повторное нажатие его кнопки снимает выделение для рисования поверх объекта.
Ctrl+щелчок меняет состав выделения, Ctrl+протягивание добавляет группу.
В «Стили» доступны «Сохранить изменения», «Сохранить как новый…» и «Карточка стиля…».
Стиль включает текст и отдельные толщины инструментов. В карточке есть предпросмотр.
Имена стилей должны отличаться; регистр и лишние пробелы не учитываются.
В карточке есть «Удалить стиль». Это не меняет объекты на снимках.
Последний выбранный или сохранённый стиль запоминается и выбирается при запуске,
если он ещё существует. Он задаёт параметры новых объектов, не меняя старые.
«Применить стиль» явно применяет уже выбранный набор к выделению.
Ctrl+Shift+V — вставить в отдельную новую вкладку.
Ctrl+C на холсте: внутри редактора копируется выделение, в других программах — весь снимок.
Ctrl+S — сохранить; Ctrl+Shift+S — сохранить под другим именем.

Темы: синяя, графитовая и светло-серая. Выберите тему в настройках или переключайте
значком темы в верхней строке; тема применяется также к модальным окнам и трею.

Данные сохраняются в data рядом с EXE, если эта папка доступна для записи.
Если приложение находится в Program Files или другой защищённой папке, данные
автоматически сохраняются в %LOCALAPPDATA%\Screenshots\data. Права администратора
для запуска не нужны. Текущий путь виден в настройках: «Открыть папку данных».
Личные снимки и настройки в архив не включены. Для переноса своих данных сначала
завершите обе версии, затем перенесите всю прежнюю папку data рядом с новым EXE.

OCR работает локально на русском, английском, испанском, французском и немецком. Tesseract,
языки Windows OCR и интернет не используются. OCR всегда берётся из папки ocr.
Язык интерфейса: Настройки → Язык интерфейса → Русский / English / Español / Français / Deutsch.
После сохранения выбора перезапустите приложение. Языки OCR выбираются отдельно в настройках.

Лицензия и уведомления .NET: runtime\LICENSE.txt, runtime\ThirdPartyNotices.txt.
Компоненты и уведомления OCR: ocr\components.json, ocr\THIRD-PARTY-NOTICES.md.
Лицензии и условия распространения: THIRD-PARTY-LICENSES.md.
Подробности: README.md.
"@
    Set-Content -LiteralPath (Join-Path $publishStaging 'НАЧНИТЕ ЗДЕСЬ.txt') -Value $startInstructions -Encoding utf8
    $englishInstructions = [IO.File]::ReadAllText((Join-Path $projectRoot 'Docs\START-HERE.en.txt')).Replace('{{VERSION}}', $appVersion)
    Set-Content -LiteralPath (Join-Path $publishStaging 'START-HERE.txt') -Value $englishInstructions -Encoding utf8
    $spanishInstructions = [IO.File]::ReadAllText((Join-Path $projectRoot 'Docs\START-HERE.es.txt')).Replace('{{VERSION}}', $appVersion)
    Set-Content -LiteralPath (Join-Path $publishStaging 'LEEME.txt') -Value $spanishInstructions -Encoding utf8
    foreach ($guide in @(@('fr','LISEZ-MOI.txt'),@('de','LIES-MICH.txt'))) {
        $guideText = [IO.File]::ReadAllText((Join-Path $projectRoot ('Docs\START-HERE.' + $guide[0] + '.txt'))).Replace('{{VERSION}}', [string]$appVersion)
        Set-Content -LiteralPath (Join-Path $publishStaging $guide[1]) -Value $guideText -Encoding utf8
    }
    python -X utf8 (Join-Path $projectRoot 'tools\prepare_user_package.py') $publishStaging --version $appVersion
    if ($LASTEXITCODE -ne 0) { throw 'Не удалось подготовить чистый пользовательский архив.' }
    $archiveStaging = Join-Path $buildRoot ($packageName + '.zip')
    Write-Output ('Упаковка .NET ' + $runtimeVersion + ' и приложения...')
    Compress-Archive -LiteralPath $publishStaging -DestinationPath $archiveStaging -CompressionLevel Optimal
    $verificationRoot = Join-Path $buildRoot 'Проверка переноса'
    Expand-Archive -LiteralPath $archiveStaging -DestinationPath $verificationRoot
    $extractedApp = Join-Path $verificationRoot $packageFolder
    $fakeProfile = Join-Path $buildRoot 'isolated-user-profile'
    $checkRoot = Join-Path $fakeProfile 'Screenshots\data'
    $fakeDotnet = Join-Path $buildRoot 'no-global-dotnet'
    New-Item -ItemType Directory -Path $fakeProfile,$fakeDotnet -Force | Out-Null
    # Block the normal data destination in this disposable extracted copy. Launch without
    # --data-dir so the real startup resolver must choose a writable user profile.
    $blockedDataPath = Join-Path $extractedApp 'data'
    [IO.File]::WriteAllText($blockedDataPath, 'Storage fallback regression check')
    $checkVariables = @{
        DOTNET_ROOT = $fakeDotnet
        DOTNET_ROOT_X64 = $fakeDotnet
        DOTNET_MULTILEVEL_LOOKUP = '0'
        DOTNET_HOST_TRACE = '1'
        DOTNET_HOST_TRACEFILE = (Join-Path $buildRoot 'host-trace.txt')
        DOTNET_HOST_TRACE_VERBOSITY = '4'
        LOCALAPPDATA = $fakeProfile
        PATH = [Environment]::GetFolderPath([Environment+SpecialFolder]::System)
        TESSDATA_PREFIX = $fakeDotnet
    }
    $previousCheckVariables = @{}
    try {
        foreach ($variableName in $checkVariables.Keys) {
            $previousCheckVariables[$variableName] = [Environment]::GetEnvironmentVariable($variableName, 'Process')
            [Environment]::SetEnvironmentVariable($variableName, $checkVariables[$variableName], 'Process')
        }
        Write-Output 'Проверка распакованного EXE с изолированным поиском .NET...'
        $checkedProcess = Start-Process -FilePath (Join-Path $extractedApp 'Screenshots.exe') -ArgumentList '--self-test' -WorkingDirectory $fakeDotnet -WindowStyle Hidden -Wait -PassThru
        if ($checkedProcess.ExitCode -ne 0) { throw ('Автономная сборка не прошла проверки. Код: ' + $checkedProcess.ExitCode) }
        $interfaceReports = @{}
        foreach ($interfaceId in @('en','es','fr','de')) {
            $interfaceRoot = Join-Path $buildRoot ('ui-' + $interfaceId)
            $interfaceProcess = Start-Process -FilePath (Join-Path $extractedApp 'Screenshots.exe') -ArgumentList @('--check-language',$interfaceId,'--data-dir',('"' + $interfaceRoot + '"')) -WorkingDirectory $fakeDotnet -WindowStyle Hidden -Wait -PassThru
            if ($interfaceProcess.ExitCode -ne 0) { throw ('Проверка интерфейса ' + $interfaceId + ' не пройдена: ' + $interfaceRoot) }
            $interfaceReports[$interfaceId] = Get-Content -LiteralPath (Join-Path $interfaceRoot 'language-checks.json') -Raw | ConvertFrom-Json
        }
    } finally {
        foreach ($variableName in $previousCheckVariables.Keys) { [Environment]::SetEnvironmentVariable($variableName, $previousCheckVariables[$variableName], 'Process') }
    }
    $checks = Get-Content -LiteralPath (Join-Path $checkRoot 'checks.json') -Raw | ConvertFrom-Json
    $languageChecks = $interfaceReports['en']
    $spanishChecks = $interfaceReports['es']
    $expectedOcr = Join-Path $extractedApp 'ocr\tesseract.exe'
    if (-not $checks.ocr.bundled -or -not ([string]$checks.ocr.engine).Equals($expectedOcr, [StringComparison]::OrdinalIgnoreCase) -or @($interfaceReports.Values | Where-Object { $_.failed -ne 0 }).Count -gt 0) { throw 'Не подтверждены встроенное OCR или языки интерфейса.' }
    if (-not [IO.Path]::GetFullPath($checks.dataDirectory).Equals([IO.Path]::GetFullPath($checkRoot), [StringComparison]::OrdinalIgnoreCase) -or [IO.File]::ReadAllText($blockedDataPath) -ne 'Storage fallback regression check') { throw 'Не подтверждён автоматический выбор папки данных в профиле пользователя.' }
    $expectedRuntimeDirectory = [IO.Path]::GetFullPath((Join-Path $extractedApp ('runtime\shared\Microsoft.NETCore.App\' + $runtimeVersion))).TrimEnd('\')
    $actualRuntimeDirectory = [IO.Path]::GetFullPath($checks.runtime.directory).TrimEnd('\')
    if ($checks.failed -ne 0 -or $checks.passed -lt 1 -or $checks.runtime.architecture -ne 'X64' -or -not $actualRuntimeDirectory.Equals($expectedRuntimeDirectory, [StringComparison]::OrdinalIgnoreCase)) { throw 'Не подтверждён запуск на вложенном .NET x64.' }
    $trace = Get-Content -LiteralPath (Join-Path $buildRoot 'host-trace.txt') -Raw
    $expectedHost = Join-Path $extractedApp ('runtime\host\fxr\' + $runtimeVersion + '\hostfxr.dll')
    if (-not $trace.Contains($expectedHost, [StringComparison]::OrdinalIgnoreCase)) { throw 'Не подтверждено использование вложенного hostfxr.' }
    $publishedHash = (Get-FileHash -LiteralPath (Join-Path $publishStaging 'Screenshots.dll') -Algorithm SHA256).Hash
    $extractedHash = (Get-FileHash -LiteralPath (Join-Path $extractedApp 'Screenshots.dll') -Algorithm SHA256).Hash
    if ($publishedHash -ne $extractedHash -or (Test-Path -LiteralPath (Join-Path $publishStaging 'data'))) { throw 'Состав архива не прошёл проверку.' }
    $destination = Join-Path $projectRoot ('dist\' + $packageName)
    if ((Test-Path -LiteralPath $destination) -or (Test-Path -LiteralPath ($destination + '.zip'))) { $destination += '-' + [DateTime]::Now.ToString('yyyyMMdd-HHmmss') + '-' + $buildId.Substring(0,6) }
    $absoluteStaging = Confirm-WorkspacePath $publishStaging
    $absoluteDestination = Confirm-WorkspacePath $destination
    $absoluteArchiveStaging = Confirm-WorkspacePath $archiveStaging
    $absoluteArchiveDestination = Confirm-WorkspacePath ($destination + '.zip')
    Move-Item -LiteralPath $absoluteStaging -Destination $absoluteDestination
    Move-Item -LiteralPath $absoluteArchiveStaging -Destination $absoluteArchiveDestination
    $report = [ordered]@{
        applicationVersion = $appVersion
        runtimeVersion = $runtimeVersion
        platform = 'win-x64'
        passed = $checks.passed
        skipped = $checks.skipped
        failed = $checks.failed
        usesBundledRuntime = $true
        usesBundledHost = $true
        userDataFallbackValidated = $true
        bundledOcrValidated = $true
        ocrLanguages = @('rus','eng','spa','fra','deu')
        englishInterfaceChecksPassed = $languageChecks.passed
        spanishInterfaceChecksPassed = $spanishChecks.passed
        frenchInterfaceChecksPassed = $interfaceReports['fr'].passed
        germanInterfaceChecksPassed = $interfaceReports['de'].passed
        dllSha256 = $publishedHash
        archiveSha256 = (Get-FileHash -LiteralPath $absoluteArchiveDestination -Algorithm SHA256).Hash
        archive = $absoluteArchiveDestination
        checks = (Join-Path $checkRoot 'checks.json')
    }
    $report | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $buildRoot 'standalone-checks.json') -Encoding utf8
    $report | ConvertTo-Json | Write-Output
} finally {
    foreach ($variableName in $previousVariables.Keys) { [Environment]::SetEnvironmentVariable($variableName, $previousVariables[$variableName], 'Process') }
}
