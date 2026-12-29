# For an offline Windows 11 machine with .NET 8 Desktop Runtime and PowerShell 7 (Roslyn).
param([ValidatePattern('^[a-zA-Z0-9_-]+$')][string]$Configuration='Local')
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location -LiteralPath $root
$out=Join-Path $root 'bin' $Configuration
[IO.Directory]::CreateDirectory($out)|Out-Null
$ref=@{}
foreach ($set in @('Microsoft.NETCore.App','Microsoft.WindowsDesktop.App')) {
    $runtime=Get-ChildItem -LiteralPath "$env:ProgramFiles\dotnet\shared\$set" -Directory -Filter '8.*' | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
    foreach($dll in Get-ChildItem -LiteralPath $runtime.FullName -File -Filter '*.dll'){
        try { $name=[Reflection.AssemblyName]::GetAssemblyName($dll.FullName).Name }catch { continue }
        $ref[$name]=[Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($dll.FullName)
    }
}
$opt=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp12)
$syntax=[Microsoft.CodeAnalysis.SyntaxTree[]]@(foreach($unit in (Get-ChildItem -LiteralPath $root -File -Filter '*.cs' | Sort-Object Name)){
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($unit.FullName),$opt,$unit.Name)
})
$options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::WindowsApplication).WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release).WithAllowUnsafe($true).WithDeterministic($true).WithNullableContextOptions([Microsoft.CodeAnalysis.NullableContextOptions]::Enable).WithPlatform([Microsoft.CodeAnalysis.Platform]::X64)
$compiler=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('Winshot',$syntax,[Microsoft.CodeAnalysis.MetadataReference[]]@($ref.Values),$options)
$stream=[IO.MemoryStream]::new()
$result=$compiler.Emit($stream)
$warnings=@($result.Diagnostics|Where-Object {$_.Severity.ToString() -in @("Warning","Error")})
$warnings | ForEach-Object {$_.ToString()}
if(!$result.Success){ throw "Roslyn compile failed." }
[IO.File]::WriteAllBytes("$out\Winshot.dll",$stream.ToArray())
$stream.Dispose()
[IO.File]::WriteAllText("$out\Winshot.runtimeconfig.json",'{"runtimeOptions":{"tfm":"net8.0","frameworks":[{"name":"Microsoft.NETCore.App","version":"8.0.0"},{"name":"Microsoft.WindowsDesktop.App","version":"8.0.0"}]}}')
$extra=@()
$model=if(Test-Path -LiteralPath '.\u2netp.onnx'){'.\u2netp.onnx'}else{'..\u2netp.onnx'}
Copy-Item -LiteralPath $model -Destination $out
$example=if(Test-Path -LiteralPath '.\Examples'){'.\Examples'}else{'..\Examples'}
if(Test-Path -LiteralPath $example){
    [IO.Directory]::CreateDirectory("$out\Examples")|Out-Null
    foreach($file in 'Yeosu.mp4','Yeosu.mp4.winptr'){
        Copy-Item -LiteralPath (Join-Path $example $file) -Destination "$out\Examples"
    }
}
if (Test-Path Winshot.ico) { $extra+='/win32icon:Winshot.ico'; Copy-Item -LiteralPath Winshot.ico -Destination $out }
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /optimize+ /target:winexe /platform:x64 /win32manifest:app.manifest @extra /r:System.Windows.Forms.dll "/out:$out\Winshot.exe" support\Launcher.cs
if($LASTEXITCODE -ne 0) {throw "Launcher compile failed."}
Write-Output "Winshot build OK — $out"
