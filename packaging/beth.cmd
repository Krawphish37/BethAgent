@echo off
rem bin\BethAgent.exe, shorter to type. Windows' command shell runs this file and changes some questions on their way:
rem a word between percent signs, and in an argument without spaces a caret, a pipe or an ampersand.
rem Scripts and agents start bin\BethAgent.exe itself, which gets the question as it was asked (README.md).
"%~dp0bin\BethAgent.exe" %*
exit /b %ERRORLEVEL%
