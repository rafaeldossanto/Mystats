#!/usr/bin/env bash
# Limit forwarding from the app bridge, retaining replies and traffic within the bridge.
set -euo pipefail
rule=(-i br-mystats ! -o br-mystats -m conntrack ! --ctstate "ESTABLISHED,RELATED" -j DROP)
if ! iptables -w 10 -C DOCKER-USER "${rule[@]}" 2>/dev/null; then
  iptables -w 10 -I DOCKER-USER 1 "${rule[@]}"
fi
iptables -w 10 -C DOCKER-USER "${rule[@]}"
