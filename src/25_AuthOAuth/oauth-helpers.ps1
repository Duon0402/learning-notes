# Hàm hỗ trợ cho buổi #60 — nạp vào phiên PowerShell:  . .\src\25_AuthOAuth\oauth-helpers.ps1
# Chạy được trên Windows PowerShell 5.1 và PowerShell 7.

# Base64url: Base64 bỏ dấu '=' cuối, '+' → '-', '/' → '_' (JWT và PKCE đều dùng)
function ConvertTo-Base64Url([byte[]] $Bytes) {
    return [Convert]::ToBase64String($Bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_')
}

# PKCE (RFC 7636): code_verifier ngẫu nhiên, code_challenge = BASE64URL(SHA256(code_verifier))
function New-Pkce([string] $Verifier) {
    if (-not $Verifier) {
        $bytes = New-Object byte[] 32
        [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
        $Verifier = ConvertTo-Base64Url $bytes
    }
    $hash = [Security.Cryptography.SHA256]::Create().ComputeHash([Text.Encoding]::ASCII.GetBytes($Verifier))
    return [pscustomobject]@{ Verifier = $Verifier; Challenge = (ConvertTo-Base64Url $hash) }
}

# Đọc phần header (0) hoặc payload (1) của JWT — CHỈ giải mã, không kiểm chữ ký
function Read-Jwt([string] $Token, [int] $Part = 1) {
    $segment = $Token.Split('.')[$Part].Replace('-', '+').Replace('_', '/')
    $segment = $segment.PadRight($segment.Length + (4 - $segment.Length % 4) % 4, '=')
    return [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($segment)) | ConvertFrom-Json
}

# Đổi số giây Unix (exp, iat) sang giờ Việt Nam để dễ đọc
function ConvertFrom-UnixTime([long] $Seconds) {
    return [DateTimeOffset]::FromUnixTimeSeconds($Seconds).ToOffset([TimeSpan]::FromHours(7))
}
