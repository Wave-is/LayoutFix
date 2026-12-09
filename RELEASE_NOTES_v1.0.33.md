# LayoutFix 1.0.33

- Scroll Lock without a selection now recognizes interior keyboard-layout punctuation such as the comma in `hj,jn` (робот). With a verified caret range, movement uses the measured end of the word rather than the editor's Ctrl+Right boundary.
- Classic Windows Edit and WinForms Edit controls now provide caret and selection offsets directly after writable-field, process and password checks. A slow accessibility provider no longer forces those controls to guess the previous word from a clipboard fragment.
- Regression coverage includes a physical Scroll Lock press inside a word in Windows Edit and Chrome, checking the entire field rather than just the changed letters. Custom editors without a usable range are not covered by this guarantee.

Install with LayoutFix_Setup.exe or use the in-app update. The installer is unsigned.
