# LayoutFix 1.0.34

- Automatic correction never replays Enter or Tab. They reset the pending word: sending a message or moving focus must not type the previous word into the next draft. To correct the final word before sending, use Space or manual Scroll Lock.
- Test logging reports selected reasons why automatic correction skipped a token, without recording the token or chat. Repeated dictionary decisions are rate-limited.
- Windows regression coverage exercises a chat-like input that clears on Enter and checks the submission count and the empty draft.

Use LayoutFix_Setup.exe or the in-app update. The installer is unsigned.
