$project = Join-Path $PSScriptRoot 'CakeBuild/CakeBuild.csproj'
$dotnet = Get-Command dotnet -CommandType Application -ErrorAction Stop
& $dotnet.Source run --project $project -- @args
exit $LASTEXITCODE
