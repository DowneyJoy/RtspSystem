# UDP 命令测试发送器：向 MediaWallApp 发送模式切换命令
# 用法：powershell -ExecutionPolicy Bypass -File Tools/send_udp.ps1 -Command Video1
param(
    [Parameter(Mandatory=$true)]
    [ValidateSet("Video1","Video2","Video3","Rtsp","Idle")]
    [string]$Command,
    [int]$Port = 9000
)

$bytes = [System.Text.Encoding]::UTF8.GetBytes($Command)
$udp = New-Object System.Net.Sockets.UdpClient
$udp.Send($bytes, $bytes.Length, "127.0.0.1", $Port) | Out-Null
$udp.Close()
Write-Host "已发送 UDP 命令 [$Command] 到 127.0.0.1:$Port"
