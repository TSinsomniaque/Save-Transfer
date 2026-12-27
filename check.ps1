param($exe)
$ErrorActionPreference='Stop'
[void][Reflection.Assembly]::LoadFrom((Resolve-Path $exe).Path)
$t=Join-Path $PSScriptRoot ([guid]::NewGuid().ToString())
$flags=[Reflection.BindingFlags]'Static,NonPublic'
$f=[SaveTransfer.SaveFinder]
"launcher="+($f.GetField('ProgramNames',$flags).GetValue($null) -contains 'larp-launcher')
$c=[Activator]::CreateInstance($f.GetNestedType('Collector',[Reflection.BindingFlags]::NonPublic),$true)
foreach($n in 'portable','fresh','plain','app.skuza.vodka'){
 $p="$t\$n"
 [void][IO.Directory]::CreateDirectory($p)
 if($n -in 'portable','fresh'){[IO.File]::WriteAllText("$p\larp-launcher.exe",'')}
 if($n -in 'portable','app.skuza.vodka'){[void][IO.Directory]::CreateDirectory("$p\data\7952987A\saves")}
 $c.ProgramFolder("$p\larp-launcher.exe")
}
$c.Result() | ForEach-Object {"$($_.Name) destination=$($_.CanBeDestination)"}
"freshUntouched="+(-not (Test-Path "$t\fresh\data"))

$scan=$f.GetMethod('Scan',$flags)
if($scan){
 $deep=$t+('\level'*11)+'\LMB'
 [void][IO.Directory]::CreateDirectory($deep)
 [IO.File]::WriteAllText("$deep\larp-launcher.exe",'')
 $stack=[Collections.Generic.Stack[Tuple[string,int]]]::new()
 $stack.Push([Tuple]::Create($t,0))
 $args2=[object[]]::new(3)
 $args2[0]=$stack
 $args2[1]=[Threading.CancellationToken]::None
 $args2[2]=[Action[int]]{param($i)}
 $found=$scan.Invoke($null,$args2)
 "deep="+($found -contains "root|$deep")
 if($found -notcontains "root|$deep"){throw 'Deep search failed'}
 $fresh=$c.Result() | Where-Object Path -eq "$t\fresh"
 $live=$c.Result() | Where-Object Name -eq 'Vodka'
 if(!$fresh -or !$live -or ![SaveTransfer.SaveService]::Problem($live,$fresh)){throw 'Missing protection'}
 "blocked=True"
}
