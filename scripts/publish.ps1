[CmdletBinding()]
param(
    # 管理后台调用的接口地址。默认同源 /api/v1（Nginx 反代到后端），
    # 这样服务器换 IP、换域名、上 HTTPS 都不用重新打包。
    # 管理后台与 API 分域名部署时，传完整地址：-ApiBaseUrl "https://api.example.com/api/v1"
    [string]$ApiBaseUrl = "/api/v1",
    [switch]$SkipNpmInstall
)

$ErrorActionPreference = "Stop"

function Assert-Command {
    param([Parameter(Mandatory = $true)][string]$Name)

    $command = Get-Command $Name -ErrorAction SilentlyContinue
    if ($null -eq $command) {
        throw "Command not found: $Name"
    }
    return $command.Source
}

function Invoke-Native {
    param(
        [Parameter(Mandatory = $true)][string]$FilePath,
        [Parameter(Mandatory = $true)][string[]]$Arguments
    )

    & $FilePath @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "Command failed ($LASTEXITCODE): $FilePath $($Arguments -join ' ')"
    }
}

$root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$releaseRoot = Join-Path $root "release"
$packageName = "TCPMS-release-$(Get-Date -Format 'yyyyMMdd-HHmmss')"
$packageDir = Join-Path $releaseRoot $packageName
$zipPath = Join-Path $releaseRoot "$packageName.zip"
$adminOutput = Join-Path $packageDir "admin"
$backendOutput = Join-Path $packageDir "backend"
$backendProject = Join-Path $root "src/backend/TCPMS.Api/TCPMS.Api.csproj"
$releaseGuide = Join-Path $root "docs/RELEASE.md"

if ([string]::IsNullOrWhiteSpace($ApiBaseUrl)) {
    throw "ApiBaseUrl cannot be empty."
}

$ApiBaseUrl = $ApiBaseUrl.Trim()
$isRelativeBase = $ApiBaseUrl.StartsWith("/")
if ($isRelativeBase) {
    # 同源部署：只允许 /api/v1 这类以 / 开头的路径，不能带协议和域名。
    if ($ApiBaseUrl.StartsWith("//")) {
        throw "ApiBaseUrl 不能以 // 开头，同源部署请写 /api/v1。"
    }
}
else {
    $apiUri = $null
    if (-not [Uri]::TryCreate($ApiBaseUrl, [UriKind]::Absolute, [ref]$apiUri) -or
        $apiUri.Scheme -notin @("http", "https")) {
        throw "ApiBaseUrl 要么是以 / 开头的同源路径（如 /api/v1），要么是完整的 http/https 地址。"
    }
}

$null = Assert-Command "npm"
$null = Assert-Command "dotnet"

New-Item -ItemType Directory -Path $releaseRoot -Force | Out-Null
if (Test-Path -LiteralPath $packageDir) {
    throw "Release directory already exists: $packageDir"
}
New-Item -ItemType Directory -Path $packageDir -Force | Out-Null

$previousApiBaseUrl = $env:VITE_API_BASE_URL
$env:VITE_API_BASE_URL = $ApiBaseUrl.TrimEnd("/")

# esbuild 和 dotnet 都会往 TEMP 写临时文件；部分 Windows 环境系统 Temp 无写权限，
# 构建会以 "remove C:\Users\...\Temp\esbuild-xxx: Access is denied" 中断。
# 统一把 TEMP/TMP 指到项目内的 .tmp-build（已 gitignore），结束后还原。
$buildTemp = Join-Path $root ".tmp-build"
New-Item -ItemType Directory -Path $buildTemp -Force | Out-Null
$previousTemp = $env:TEMP
$previousTmp = $env:TMP
$env:TEMP = $buildTemp
$env:TMP = $buildTemp

try {
    Push-Location (Join-Path $root "src/admin")
    try {
        if (-not $SkipNpmInstall) {
            Invoke-Native "npm" @("ci", "--no-audit", "--no-fund")
        }

        Invoke-Native "npm" @(
            "run",
            "build",
            "--",
            "--outDir",
            $adminOutput,
            "--emptyOutDir"
        )
    }
    finally {
        Pop-Location
    }

    Invoke-Native "dotnet" @(
        "publish",
        $backendProject,
        "--configuration",
        "Release",
        "--output",
        $backendOutput,
        "--nologo"
    )

    if (-not (Test-Path -LiteralPath $releaseGuide)) {
        throw "Release guide not found: $releaseGuide"
    }
    Copy-Item -LiteralPath $releaseGuide -Destination (Join-Path $packageDir "RELEASE.md")

    Compress-Archive -Path (Join-Path $packageDir "*") -DestinationPath $zipPath -CompressionLevel Optimal
}
finally {
    if ($null -eq $previousApiBaseUrl) {
        Remove-Item Env:VITE_API_BASE_URL -ErrorAction SilentlyContinue
    }
    else {
        $env:VITE_API_BASE_URL = $previousApiBaseUrl
    }
    if ($null -eq $previousTemp) {
        Remove-Item Env:TEMP -ErrorAction SilentlyContinue
    }
    else {
        $env:TEMP = $previousTemp
    }
    if ($null -eq $previousTmp) {
        Remove-Item Env:TMP -ErrorAction SilentlyContinue
    }
    else {
        $env:TMP = $previousTmp
    }
}

Write-Host ""
Write-Host "Release complete."
Write-Host "Directory: $packageDir"
Write-Host "Archive: $zipPath"
if ($isRelativeBase) {
    Write-Host "Admin API: $ApiBaseUrl (同源，需由 Nginx 反代到后端)"
}
else {
    Write-Host "Admin API: $ApiBaseUrl (跨域，记得配置后端 Cors__AllowedOrigins__0)"
}
Write-Host "Swagger UI: <API URL>/swagger"
Write-Host "OpenAPI JSON: <API URL>/swagger/v1/swagger.json"
