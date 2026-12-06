@echo off
chcp 65001 >nul
cd /d "%~dp0"
echo start > logs\zip_status.txt
where py >> logs\zip_status.txt 2>&1
where python >> logs\zip_status.txt 2>&1
py -3 make_release_zip.py "DAO_Starter_0.2.0" "..\dist\DAO_Starter_Pack_1.1_Beta.zip" "龙腾世纪起源新手整合包 1.1 测试版" >> logs\zip_status.txt 2>&1 || python make_release_zip.py "DAO_Starter_0.2.0" "..\dist\DAO_Starter_Pack_1.1_Beta.zip" "龙腾世纪起源新手整合包 1.1 测试版" >> logs\zip_status.txt 2>&1
echo exit=%errorlevel% >> logs\zip_status.txt
