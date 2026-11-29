param([switch]$Run)
$ErrorActionPreference = 'Stop'
$projectRoot = $PSScriptRoot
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
try {
    foreach ($variableName in $buildVariables.Keys) {
        $previousVariables[$variableName] = [Environment]::GetEnvironmentVariable($variableName, 'Process')
        [Environment]::SetEnvironmentVariable($variableName, $buildVariables[$variableName], 'Process')
    }
    New-Item -ItemType Directory -Path $buildVariables.APPDATA,$buildVariables.LOCALAPPDATA,(Join-Path $projectRoot 'dist') -Force | Out-Null
    dotnet build (Join-Path $projectRoot 'Screenshots.csproj') -c Release --nologo -p:UseSharedCompilation=false -nr:false --configfile (Join-Path $projectRoot 'NuGet.Config')
    if ($LASTEXITCODE -ne 0) { throw 'Сборка завершилась с ошибками.' }
    $checksDirectory = Join-Path $projectRoot 'artifacts\checks'
    dotnet (Join-Path $projectRoot 'bin\Release\net10.0-windows\Screenshots.dll') --self-test --data-dir $checksDirectory
    if ($LASTEXITCODE -ne 0) { throw ('Проверки не пройдены. Отчёт: ' + (Join-Path $checksDirectory 'checks.json')) }
    [xml]$projectDefinition = [System.IO.File]::ReadAllText((Join-Path $projectRoot 'Screenshots.csproj'))
    $publishDirectory = Join-Path $projectRoot ('dist\' + $projectDefinition.Project.PropertyGroup.Version)
    $publishStaging = Join-Path $projectRoot ('artifacts\publish-' + $projectDefinition.Project.PropertyGroup.Version + '-' + [Guid]::NewGuid().ToString('N'))
    dotnet publish (Join-Path $projectRoot 'Screenshots.csproj') -c Release --no-restore --self-contained false --nologo -p:UseSharedCompilation=false -nr:false -o $publishStaging
    if ($LASTEXITCODE -ne 0) { throw 'Не удалось подготовить EXE.' }
    Copy-Item -LiteralPath (Join-Path $projectRoot 'README.md') -Destination (Join-Path $publishStaging 'README.md') -Force
    Copy-Item -LiteralPath (Join-Path $projectRoot 'Docs\THIRD-PARTY-LICENSES.md') -Destination (Join-Path $publishStaging 'THIRD-PARTY-LICENSES.md') -Force
    foreach ($notice in @('LICENSE','THIRD-PARTY-TERMS.txt')) { Copy-Item -LiteralPath (Join-Path $projectRoot $notice) -Destination $publishStaging -Force }
    python -X utf8 (Join-Path $projectRoot 'tools\prepare_user_package.py') $publishStaging --version $projectDefinition.Project.PropertyGroup.Version
    if ($LASTEXITCODE -ne 0) { throw 'Не удалось подготовить состав пользовательской сборки.' }
    if (Test-Path -LiteralPath $publishDirectory) { $publishDirectory += '-' + [DateTime]::Now.ToString('yyyyMMdd-HHmmss') + '-' + [Guid]::NewGuid().ToString('N').Substring(0, 6) }
    $workspacePrefix = [System.IO.Path]::GetFullPath($projectRoot).TrimEnd([System.IO.Path]::DirectorySeparatorChar) + [System.IO.Path]::DirectorySeparatorChar
    $absoluteStaging = [System.IO.Path]::GetFullPath($publishStaging)
    $absoluteDestination = [System.IO.Path]::GetFullPath($publishDirectory)
    if (-not $absoluteStaging.StartsWith($workspacePrefix, [StringComparison]::OrdinalIgnoreCase) -or -not $absoluteDestination.StartsWith($workspacePrefix, [StringComparison]::OrdinalIgnoreCase)) { throw 'Папки сборки должны находиться внутри проекта.' }
    Move-Item -LiteralPath $absoluteStaging -Destination $absoluteDestination
    $shortcutShell = New-Object -ComObject WScript.Shell
    $applicationShortcut = $shortcutShell.CreateShortcut((Join-Path $projectRoot 'Скриншоты.lnk'))
    $applicationShortcut.TargetPath = Join-Path $publishDirectory 'Screenshots.exe'
    $applicationShortcut.WorkingDirectory = $projectRoot
    $applicationShortcut.IconLocation = (Join-Path $publishDirectory 'Screenshots.exe') + ',0'
    $applicationShortcut.Description = 'Скриншоты — редактор с сохранением вкладок'
    $applicationShortcut.Save()
    $englishShortcut = $shortcutShell.CreateShortcut((Join-Path $projectRoot 'Screenshots.lnk'))
    $englishShortcut.TargetPath = Join-Path $publishDirectory 'Screenshots.exe'
    $englishShortcut.WorkingDirectory = $projectRoot
    $englishShortcut.IconLocation = (Join-Path $publishDirectory 'Screenshots.exe') + ',0'
    $englishShortcut.Description = 'Screenshots — screenshot editor'
    $englishShortcut.Save()
    $packageName = 'Screenshots-' + $projectDefinition.Project.PropertyGroup.Version + '-Windows'
    $packageStaging = Join-Path $projectRoot ('artifacts\package-' + [Guid]::NewGuid().ToString('N'))
    $packageDirectory = Join-Path $packageStaging $packageName
    New-Item -ItemType Directory -Path $packageDirectory -Force | Out-Null
    Get-ChildItem -LiteralPath $publishDirectory | Copy-Item -Destination $packageDirectory -Recurse
    Copy-Item -LiteralPath (Join-Path $projectRoot 'Screenshots.portable.json') -Destination $packageDirectory
    $startInstructions = @"
Скриншоты $($projectDefinition.Project.PropertyGroup.Version)

1. Полностью распакуйте папку из архива в удобное место с правом записи.
2. Завершите старую версию через «Выйти» в меню трея.
3. Запустите Screenshots.exe. Файлы в этой папке должны оставаться вместе.

Нужен .NET Desktop Runtime 10 x64. На компьютере разработки он уже установлен.
Установка самого приложения не требуется. Работа локальная, без сервера.
OCR и пять языков (русский, английский, испанский, французский, немецкий) уже включены в ocr. Устанавливать Tesseract
или языковые пакеты Windows для распознавания не требуется.
Язык интерфейса: Настройки → Язык интерфейса → Русский / English / Español / Français / Deutsch.
После сохранения выбора перезапустите приложение.

«+» справа от вкладок или Ctrl+N — белый холст для эскиза. Кнопка «Холст» меняет его границы.
Ctrl+V / «Вставить» — изображение из буфера. В пустой вкладке оно станет снимком;
в готовом снимке — отдельным редактируемым объектом.
Ctrl+Shift+V — вставить в отдельную новую вкладку, Ctrl+O — открыть файл.
Ctrl+S — сохранить, Ctrl+Shift+S — сохранить под другим именем.

Темы: синяя, графитовая и светло-серая — переключение в верхней строке и настройках.
Данные сохраняются в data рядом с EXE, если папка доступна для записи. В защищённых
папках, включая Program Files, автоматически используется %LOCALAPPDATA%\Screenshots\data.
Точный путь виден в настройках приложения. Запуск от администратора не требуется.
Для переноса своих данных сначала завершите приложение, затем перенесите всю
папку data из предыдущей версии рядом с этим EXE. Ваши снимки в архив не включены.
Точный путь папки данных указан в настройках приложения.

Подробности и ограничения — README.md. Лицензии: THIRD-PARTY-LICENSES.md.
"@
    Set-Content -LiteralPath (Join-Path $packageDirectory 'НАЧНИТЕ ЗДЕСЬ.txt') -Value $startInstructions -Encoding utf8
    $englishInstructions = [IO.File]::ReadAllText((Join-Path $projectRoot 'Docs\START-HERE.en.txt')).Replace('{{VERSION}}', [string]$projectDefinition.Project.PropertyGroup.Version)
    Set-Content -LiteralPath (Join-Path $packageDirectory 'START-HERE.txt') -Value $englishInstructions -Encoding utf8
    $spanishInstructions = [IO.File]::ReadAllText((Join-Path $projectRoot 'Docs\START-HERE.es.txt')).Replace('{{VERSION}}', [string]$projectDefinition.Project.PropertyGroup.Version)
    Set-Content -LiteralPath (Join-Path $packageDirectory 'LEEME.txt') -Value $spanishInstructions -Encoding utf8
    foreach ($guide in @(@('fr','LISEZ-MOI.txt'),@('de','LIES-MICH.txt'))) {
        $guideText = [IO.File]::ReadAllText((Join-Path $projectRoot ('Docs\START-HERE.' + $guide[0] + '.txt'))).Replace('{{VERSION}}', [string]$projectDefinition.Project.PropertyGroup.Version)
        Set-Content -LiteralPath (Join-Path $packageDirectory $guide[1]) -Value $guideText -Encoding utf8
    }
    python -X utf8 (Join-Path $projectRoot 'tools\prepare_user_package.py') $packageDirectory --version $projectDefinition.Project.PropertyGroup.Version
    if ($LASTEXITCODE -ne 0) { throw 'Не удалось подготовить чистый пользовательский архив.' }
    $archivePath = Join-Path $projectRoot ('dist\' + $packageName + '.zip')
    if (Test-Path -LiteralPath $archivePath) { $archivePath = Join-Path $projectRoot ('dist\' + $packageName + '-' + [DateTime]::Now.ToString('yyyyMMdd-HHmmss') + '.zip') }
    Compress-Archive -LiteralPath $packageDirectory -DestinationPath $archivePath -CompressionLevel Optimal
    Write-Output ('Готово: ' + (Join-Path $publishDirectory 'Screenshots.exe'))
    Write-Output ('Архив: ' + $archivePath)
} finally {
    foreach ($variableName in $previousVariables.Keys) { [Environment]::SetEnvironmentVariable($variableName, $previousVariables[$variableName], 'Process') }
}
if ($Run) { Start-Process -FilePath (Join-Path $publishDirectory 'Screenshots.exe') -WorkingDirectory $publishDirectory }
