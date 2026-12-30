# Gera Reator.exe com o compilador que já vem no Windows. Feche o Reator antes.
# -Fotos <pasta>: em vez do programa, gera imagens dos estados e o ícone.
param([string]$Fotos)
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$comum = '/nologo', '/nowarn:1690', '/optimize+', '/platform:x64', '/target:winexe', '/codepage:65001', '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll',
         "/win32manifest:$PSScriptRoot\src\app.manifest"
$fontes = "$PSScriptRoot\src\Sensores.cs", "$PSScriptRoot\src\Baterias.cs", "$PSScriptRoot\src\Discord.cs", "$PSScriptRoot\src\Quadros.cs", "$PSScriptRoot\src\QuadrosWindows.cs", "$PSScriptRoot\src\Vidro.cs", "$PSScriptRoot\src\Reator.cs"
if ($Fotos) {
    $exe = Join-Path $Fotos 'fotos.exe'
    & $csc $comum /define:FOTO "/out:$exe" $fontes
    if ($LASTEXITCODE -eq 0) { Start-Process $exe -ArgumentList "`"$Fotos`"" -Wait }
} else {
    & $csc $comum "/win32icon:$PSScriptRoot\src\reator.ico" "/out:$PSScriptRoot\Reator.exe" $fontes
}
exit $LASTEXITCODE
