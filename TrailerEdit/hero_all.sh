#!/bin/zsh
cd "${0:A:h}"
for w in "$@"; do
  start=$(date +%s)
  ./capture.sh configs/hero_w$w.json 2>&1 | grep -v -E "memorysetup|UnityMemory"
  echo "hero_w$w took $(( $(date +%s) - start ))s"
done
