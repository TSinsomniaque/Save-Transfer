param($exe)
$ErrorActionPreference='Stop'
[void][Reflection.Assembly]::LoadFrom((Resolve-Path $exe).Path)
$t=Join-Path $PSScriptRoot ([guid]::NewGuid().ToString())
$r="$t\SHADDER-v11.0-Windows"
$s="$r\bin\portable\data\7952987A\saves"
$b="$t\Dagorhir\saves"
foreach($p in $s,$b){[void][IO.Directory]::CreateDirectory($p)}
[IO.File]::WriteAllText("$s\test.txt",'fixture')
"nested="+([SaveTransfer.SaveService]::ResolvePicked($r) -eq $s)
"direct="+([SaveTransfer.SaveService]::ResolvePicked("$t\Dagorhir") -eq $b)
[void][IO.Directory]::CreateDirectory("$r\bin\portable\data\12345678\saves")
"ambiguousRejected="+($null -eq [SaveTransfer.SaveService]::ResolvePicked("$r\bin\portable"))
$m=[SaveTransfer.SaveFinder].GetMethod('NameOf',[Reflection.BindingFlags]'Static,NonPublic')
"label="+$m.Invoke($null,@($r))
$f=[SaveTransfer.SaveService]::Describe($s,'src',0)
$to=[SaveTransfer.SaveService]::Describe($b,'dst',[SaveTransfer.SaveKind]::Runner)
$f.Kind=[SaveTransfer.SaveKind]::Runner
[void][SaveTransfer.SaveService]::Transfer($f,$to,{param($x)})
"transfer="+[IO.File]::ReadAllText("$b\test.txt")
