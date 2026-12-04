#!/usr/bin/env bash
set -euo pipefail

for dashboard in \
  dev/bench/cli/index.html \
  dev/bench/ps/index.html \
  dev/bench/startup-cli/index.html \
  dev/bench/startup-ps/index.html \
  dev/test-coverage/index.html; do
  if [[ ! -f "gh-pages-data/$dashboard" ]]; then
    echo "::error::Missing dashboard: $dashboard" >&2
    exit 1
  fi
done

mkdir -p pages/dev
cp -R gh-pages-data/dev/bench gh-pages-data/dev/test-coverage pages/dev/
touch pages/.nojekyll
