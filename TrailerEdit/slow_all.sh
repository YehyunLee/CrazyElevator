#!/bin/zsh
cd "${0:A:h}"
for c in "$@"; do
  start=$(date +%s)
  ./capture.sh configs/$c.json 2>&1 | grep -v -E "memorysetup|UnityMemory"
  echo "$c took $(( $(date +%s) - start ))s"
done
