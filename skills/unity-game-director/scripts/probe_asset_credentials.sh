#!/usr/bin/env bash
set -euo pipefail

# Prints exactly one line per key in the form KEY=SET or KEY=MISSING.
# The literal SET/MISSING tokens are a contract the skills quote verbatim in
# reports, so callers can tell a real credential blocker from an assumption.
PROBE_SNIPPET='
  report_key() {
    if [ -n "${2:-}" ]; then
      printf "%s=SET\n" "$1"
    else
      printf "%s=MISSING\n" "$1"
    fi
  }
  report_key TRIPO_API_KEY "${TRIPO_API_KEY:-}"
  report_key GEMINI_API_KEY "${GEMINI_API_KEY:-}"
  report_key ELEVENLABS_API_KEY "${ELEVENLABS_API_KEY:-}"
  report_key FAL_KEY "${FAL_KEY:-}"
  # Higgsfield accepts one combined key or an id and secret pair; report it as HF_KEY either way.
  hf_id="${HF_API_KEY:-${HF_API_KEY_ID:-}}"
  hf_secret="${HF_API_SECRET:-${HF_API_KEY_SECRET:-}}"
  if [ -n "${HF_KEY:-}" ] || { [ -n "$hf_id" ] && [ -n "$hf_secret" ]; }; then
    report_key HF_KEY set
  else
    report_key HF_KEY ""
  fi
'

if command -v zsh >/dev/null 2>&1; then
  zsh -lc '
    source "$HOME/.zprofile" >/dev/null 2>&1 || true
    source "$HOME/.zshrc" >/dev/null 2>&1 || true
    '"$PROBE_SNIPPET"
else
  bash -lc '
    source "$HOME/.bash_profile" >/dev/null 2>&1 || true
    source "$HOME/.bashrc" >/dev/null 2>&1 || true
    '"$PROBE_SNIPPET"
fi
