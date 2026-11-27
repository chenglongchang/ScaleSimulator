param(
    [string]$Port = "COM6",
    [int]$Baud = 9600,
    [int]$Seconds = 25,
    [string]$Out = "com6.txt"
)

$p = New-Object System.IO.Ports.SerialPort($Port, $Baud, 'None', 8, 'One')
$p.ReadTimeout = 300
$p.Open()

$sb = New-Object System.Text.StringBuilder
$deadline = (Get-Date).AddSeconds($Seconds)
while ((Get-Date) -lt $deadline) {
    try {
        $s = $p.ReadExisting()
        if ($s.Length -gt 0) { [void]$sb.Append($s) }
    } catch { }
    Start-Sleep -Milliseconds 50
}
$p.Close()
[System.IO.File]::WriteAllText($Out, $sb.ToString(), [System.Text.Encoding]::ASCII)
