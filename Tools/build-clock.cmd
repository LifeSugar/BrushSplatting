@echo off
setlocal
pushd "%~dp0"
cl /nologo /O2 /MT /EHsc /LD /std:c++17 BrushClock.cpp /link /OUT:BrushClock.dll
set RESULT=%ERRORLEVEL%
popd
exit /b %RESULT%
