param([string]$OutDir = "$PSScriptRoot\bin",[switch]$Test)
$ErrorActionPreference='Stop'
& "$PSScriptRoot\restore.ps1" -Offline
$bin=[IO.Path]::GetFullPath($OutDir)
[IO.Directory]::CreateDirectory($bin) | Out-Null
$refs=[Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
$dirs=@('Microsoft.WindowsDesktop.App','Microsoft.NETCore.App')|ForEach-Object {
    Get-ChildItem "$env:ProgramFiles\dotnet\shared\$_" -Directory | Where-Object Name -like '8.0.*' | Sort-Object {[version]$_.Name} -Descending | Select-Object -First 1
}
$seen=@{}
foreach ($dir in $dirs) {
    Get-ChildItem $dir.FullName -Filter '*.dll' | ForEach-Object {
        if (!$seen[$_.Name]) {
            try { [void][Reflection.AssemblyName]::GetAssemblyName($_.FullName)
                $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_.FullName))
                $seen[$_.Name]=1
            } catch [System.BadImageFormatException] {}
        }
    }
}
$trees=[Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
Copy-Item -LiteralPath "$PSScriptRoot\lib\Markdig.dll" -Destination "$bin\Markdig.dll" -Force
Copy-Item -LiteralPath "$PSScriptRoot\lib\sd.zip" -Destination "$bin\sd.zip" -Force
$refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile("$bin\Markdig.dll"))
$extra = @('sherpa-onnx.dll','sherpa-onnx-c-api.dll','onnxruntime.dll','System.Speech.dll','speech-license.txt','speech-notices.txt','sherpa-license.txt','ort-license.txt','ort-notices.txt')
foreach ($name in $extra) {
    Copy-Item -LiteralPath "$PSScriptRoot\lib\$name" -Destination "$bin\$name" -Force
    if ($name -in 'sherpa-onnx.dll','System.Speech.dll') {
        $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile("$bin\$name"))
    }
}
Get-ChildItem "$PSScriptRoot\*.cs" -Exclude Launcher.cs | ForEach-Object {
    $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($_.FullName), $null, $_.Name))
}
$opt=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::WindowsApplication).WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release)
if ($Test) {
    Get-ChildItem "$PSScriptRoot\tests\*.cs" | ForEach-Object {
        $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($_.FullName), $null, $_.Name))
    }
    $opt=$opt.WithMainTypeName('QiMo.Tests').WithOutputKind([Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication)
}
$comp=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('QiMo', $trees, $refs, $opt)
$stream=[IO.MemoryStream]::new()
$result=$comp.Emit($stream)
$result.Diagnostics | Where-Object {$_.Severity -in 'Error','Warning'} | ForEach-Object { $_.ToString() }
if (!$result.Success) { throw 'Build failed' }
[IO.File]::WriteAllBytes("$bin\QiMo.dll",$stream.ToArray())
[IO.File]::WriteAllText("$bin\QiMo.runtimeconfig.json",'{"runtimeOptions":{"tfm":"net8.0","framework":{"name":"Microsoft.WindowsDesktop.App","version":"8.0.0"},"configProperties":{"System.Runtime.Serialization.EnableUnsafeBinaryFormatterSerialization":false}}}')
if (!$Test) {
  $resources = $extra | ForEach-Object { "/resource:$bin\$_,$_" }
  $fx="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
  $metadata=@('Foundation','Graphics','Media','Globalization','Storage') | ForEach-Object {"/r:$env:WINDIR\System32\WinMetadata\Windows.$_.winmd"}
  & "$fx\csc.exe" /nologo /optimize+ /target:winexe /platform:x64 /utf8output /codepage:65001 "/r:$fx\System.Runtime.dll" "/r:$fx\System.Runtime.InteropServices.WindowsRuntime.dll" "/r:$fx\System.Runtime.WindowsRuntime.dll" @metadata "/win32icon:$PSScriptRoot\QiMo.ico" "/resource:$bin\QiMo.dll,QiMo.dll" "/resource:$bin\sd.zip,sd.zip" "/resource:$bin\Markdig.dll,Markdig.dll" "/resource:$PSScriptRoot\lib\markdig-license.txt,markdig-license.txt" "/resource:$bin\QiMo.runtimeconfig.json,QiMo.runtimeconfig.json" @resources "/out:$bin\QiMo.exe" "$PSScriptRoot\Launcher.cs"
  if ($LASTEXITCODE) { throw 'Launcher build failed' }
}
"Built $bin"
