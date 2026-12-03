# LayoutFix 1.0.31

- Manual correction checks the whole token around the caret in editors that expose a usable text range. A partial suffix is extended and verified before replacement. Explicit punctuation-only selections can be corrected when the source is known and the result maps back unambiguously.
- Automatic correction skips the remainder of an incomplete token after input loss, a rejected target, or a word-length overflow.
- LayoutFix distinguishes left and right Shift releases from its own synthetic key restoration and blocks stale restores. Optional diagnostics report modifier transitions and word-boundary decisions without recording the text.
- Selection checks batch accessibility metadata to reduce repeated calls to the editor. Password and focus safeguards remain in place.

Use the per-user Windows x64 installer or the in-app update. The installer is unsigned; a SHA-256 checksum accompanies the download.
