#!/usr/bin/env bash
set -e

script_directory="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
exec dotnet run --project "$script_directory/CakeBuild/CakeBuild.csproj" -- "$@"
