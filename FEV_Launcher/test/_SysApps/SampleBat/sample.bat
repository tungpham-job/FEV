@echo off
echo Working folder: %CD%
if exist data.txt (
  echo OK: data.txt was found with a relative path.
) else (
  echo NG: data.txt was NOT found.
)
pause
