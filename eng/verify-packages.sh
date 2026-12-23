#!/usr/bin/env bash
# 验证打好的 NuGet 包真的能用：检查包内容，再用这两个包编译 sample、启动并请求每个端点。
# 用法：eng/verify-packages.sh <nupkg 目录> <版本>
set -euo pipefail

if [[ $# -ne 2 ]]; then
  echo "用法：$0 <nupkg 目录> <版本>" >&2
  exit 2
fi

packages=$(cd "$1" && pwd)
version=$2
root=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
work=$(mktemp -d)
server=

cleanup() {
  if [[ -n $server ]]; then
    kill "$server" 2>/dev/null || true
    wait "$server" 2>/dev/null || true
  fi
  rm -rf "$work"
}
trap cleanup EXIT

fail() {
  echo "验证失败：$1" >&2
  exit 1
}

require_entry() {
  local package="$packages/$1.$version.nupkg"
  [[ -f $package ]] || fail "找不到 $package"

  local entries
  entries=$(unzip -Z1 "$package")
  grep -qxF "$2" <<<"$entries" || fail "$1 包里没有 $2"
}

require_entry MinimalEndpoints.Abstractions lib/net8.0/MinimalEndpoints.Abstractions.dll
require_entry MinimalEndpoints.Generator analyzers/dotnet/cs/MinimalEndpoints.Generator.dll

# 用独立的包目录还原，避免命中本机缓存里的同版本旧包。
consumer="$work/SampleWebApi"
mkdir -p "$consumer"
cp "$root/samples/SampleWebApi/Program.cs" "$consumer/"
cp -R "$root/samples/SampleWebApi/Endpoints" "$consumer/"

cat >"$consumer/nuget.config" <<XML
<configuration>
  <packageSources>
    <clear />
    <add key="local" value="$packages" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="local"><package pattern="MinimalEndpoints.*" /></packageSource>
    <packageSource key="nuget.org"><package pattern="*" /></packageSource>
  </packageSourceMapping>
</configuration>
XML

cat >"$consumer/SampleWebApi.csproj" <<XML
<Project Sdk="Microsoft.NET.Sdk.Web">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <UseAppHost>false</UseAppHost>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
    <RestorePackagesPath>$work/packages</RestorePackagesPath>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="MinimalEndpoints.Abstractions" Version="[$version]" />
    <PackageReference Include="MinimalEndpoints.Generator" Version="[$version]" PrivateAssets="all" />
  </ItemGroup>
</Project>
XML

cp "$root/global.json" "$consumer/"
(cd "$consumer" && dotnet build --configuration Release --nologo --output "$work/out")

# Development 会启用作用域校验，能暴露更多注册问题。
log="$work/server.log"
(
  cd "$work/out"
  export DOTNET_ROLL_FORWARD=Major ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS=http://127.0.0.1:0
  exec dotnet SampleWebApi.dll
) >"$log" 2>&1 &
server=$!

url=
for _ in $(seq 1 60); do
  url=$(sed -n 's/.*Now listening on: \(http:[^ ]*\).*/\1/p' "$log" | head -n 1)
  [[ -n $url ]] && break
  kill -0 "$server" 2>/dev/null || break
  sleep 0.5
done

if [[ -z $url ]]; then
  cat "$log" >&2
  fail "sample 没有启动"
fi

expect() {
  local actual
  actual=$(curl -s -o /dev/null -w '%{http_code}' --max-time 10 -X "$1" "$url$2")
  echo "$1 $2 -> $actual"
  [[ $actual == "$3" ]] || fail "$1 $2 应为 $3，实际为 $actual"
}

expect GET /hello 200
expect GET /hello/bob 200
expect GET /weather 200
expect GET /api/items 200
expect GET /api/items/3 200
expect POST /api/items 201
expect GET /skipped 404

echo "包验证通过：$version"
