# Shift recovery work — 2026-11-18 (unreleased)

Working changes:
- ModifierDiagnostic records left/right Shift transitions, hardware/external-injected/LayoutFix/restore source, event timestamp, logical left/right state and blocked stale restoration. No typed characters or clipboard content. Existing LoggingEnabled gates file output.
- Restoration has a separate injected marker. The keyboard hook rejects a stale Shift restore after observing an external key-up. Intentional selection Shift events are not suppressed.
- Unit cases cover both sides, release-before-restore, repress and independent sides.
- Browser harness accepts release0/release5/release20/release100 plus holdrightshift. It checks state before cleanup, then checks following lowercase input.

Validation: 258 infrastructure tests passed; Windows E2E project built without warnings/errors. Chrome release0 and Edge release20 did not reach the action: isolated test documents failed to load. These are NOT successful Shift E2E results. Computer Use list_windows also timed out on initial call, retry, and retry after kernel reset. Do not claim all glitches fixed or publish this change as verified before real E2E passes.

Existing 1.0.30 does NOT contain these changes. Other manual-capture errors remain separate work; do not remove password/focus safety checks to hide them.
