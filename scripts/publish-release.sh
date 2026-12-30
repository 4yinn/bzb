#!/usr/bin/env bash
set -euo pipefail

VERSION="1.0.0"
CONFIGURATION="Release"
OUTPUT_DIR="dist"
SELF_CONTAINED="true"
SINGLE_FILE="true"
SKIP_TESTS="false"
TARGETS=("win-x64" "win-arm64" "linux-x64" "linux-arm64" "osx-x64" "osx-arm64")

usage() {
  cat <<EOF
Uso: $0 [opções]

Opções:
  -v, --version <versão>        Versão do app (padrão: 1.0.0)
  -c, --configuration <config>  Debug ou Release (padrão: Release)
  -t, --targets <lista>         RIDs separados por vírgula (ex: linux-x64,osx-arm64)
  -o, --output <diretório>      Diretório de saída (padrão: dist)
  --no-self-contained           Publica dependente de framework
  --no-single-file              Desativa PublishSingleFile
  --skip-tests                  Pula a execução de dotnet test
  -h, --help                    Exibe esta ajuda
EOF
}

while [[ $# -gt 0 ]]; do
  case "$1" in
    -v|--version)
      VERSION="$2"
      shift 2
      ;;
    -c|--configuration)
      CONFIGURATION="$2"
      shift 2
      ;;
    -t|--targets)
      IFS=',' read -r -a TARGETS <<< "$2"
      shift 2
      ;;
    -o|--output)
      OUTPUT_DIR="$2"
      shift 2
      ;;
    --no-self-contained)
      SELF_CONTAINED="false"
      shift
      ;;
    --no-single-file)
      SINGLE_FILE="false"
      shift
      ;;
    --skip-tests)
      SKIP_TESTS="true"
      shift
      ;;
    -h|--help)
      usage
      exit 0
      ;;
    *)
      echo "Opção desconhecida: $1" >&2
      usage
      exit 1
      ;;
  esac
done

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
APP_PROJECT="$REPO_ROOT/src/app/Bzb.App.csproj"
SOLUTION_PATH="$REPO_ROOT/bzb.slnx"

if [[ "$OUTPUT_DIR" = /* ]]; then
  RESOLVED_OUTPUT_DIR="$OUTPUT_DIR"
else
  RESOLVED_OUTPUT_DIR="$REPO_ROOT/$OUTPUT_DIR"
fi

get_tfm_for_rid() {
  local rid="$1"
  case "$rid" in
    win-*) echo "net11.0-windows10.0.19041.0" ;;
    osx-*) echo "net11.0-macos" ;;
    *)     echo "net11.0" ;;
  esac
}

echo "=== Bzb Release Builder ==="
echo "Versão:        $VERSION"
echo "Configuração:  $CONFIGURATION"
echo "Alvos:         ${TARGETS[*]}"
echo "SelfContained: $SELF_CONTAINED"
echo "SingleFile:    $SINGLE_FILE"
echo "Saída:         $RESOLVED_OUTPUT_DIR"
echo ""

if [[ "$SKIP_TESTS" != "true" ]]; then
  echo "Executando testes..."
  dotnet test "$SOLUTION_PATH" -c "$CONFIGURATION"
  echo ""
fi

mkdir -p "$RESOLVED_OUTPUT_DIR"

FAILED_COUNT=0

for rid in "${TARGETS[@]}"; do
  tfm="$(get_tfm_for_rid "$rid")"
  publish_dir="$RESOLVED_OUTPUT_DIR/$VERSION/$rid"

  echo "Publicando para $rid ($tfm)..."
  rm -rf "$publish_dir"

  if ! dotnet publish "$APP_PROJECT" \
    -c "$CONFIGURATION" \
    -r "$rid" \
    -p:BzbPlatformTargetFramework="$tfm" \
    -p:Version="$VERSION" \
    -p:SelfContained="$SELF_CONTAINED" \
    -p:PublishSingleFile="$SINGLE_FILE" \
    -p:IncludeNativeLibrariesForSelfExtract=true \
    -p:DebugType=None \
    -p:DebugSymbols=false \
    -p:EnableWindowsTargeting=true \
    -o "$publish_dir"; then
    echo "AVISO: Falha ao publicar para $rid ($tfm)." >&2
    FAILED_COUNT=$((FAILED_COUNT + 1))
    continue
  fi

  if [[ "$rid" == win-* ]] && command -v zip >/dev/null 2>&1; then
    archive_path="$RESOLVED_OUTPUT_DIR/bzb-$VERSION-$rid.zip"
    rm -f "$archive_path"
    (cd "$publish_dir" && zip -qr "$archive_path" .)
  else
    archive_path="$RESOLVED_OUTPUT_DIR/bzb-$VERSION-$rid.tar.gz"
    rm -f "$archive_path"
    tar -czf "$archive_path" -C "$publish_dir" .
  fi

  echo "Pacote gerado: $archive_path"
done

if [[ "$FAILED_COUNT" -gt 0 ]]; then
  echo "AVISO: $FAILED_COUNT alvo(s) falharam." >&2
  exit 1
fi
