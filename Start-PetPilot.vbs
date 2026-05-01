Option Explicit

Dim shell
Dim fso
Dim repoRoot
Dim scriptPath
Dim command

Set shell = CreateObject("WScript.Shell")
Set fso = CreateObject("Scripting.FileSystemObject")
repoRoot = fso.GetParentFolderName(WScript.ScriptFullName)
scriptPath = fso.BuildPath(repoRoot, "scripts\Start-PetPilot.ps1")
command = "powershell -NoProfile -ExecutionPolicy Bypass -File """ & scriptPath & """"

shell.Run command, 0, False
