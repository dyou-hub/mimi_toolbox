param(
    [Parameter(Mandatory = $true)][ValidateSet('query', 'enable', 'disable')][string]$Action,
    [ValidatePattern('^MiniToolboxBlackSharkCooler(?:\.Test-[a-f0-9]+)?$')][string]$TaskName = 'MiniToolboxBlackSharkCooler',
    [string]$Executable,
    [string]$WorkingDirectory
)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)

function Find-Task($Folder, [string]$Name) {
    try { return $Folder.GetTask($Name) }
    catch {
        $baseException = $_.Exception.GetBaseException()
        # Missing task is a normal disabled state. Do not hide access/service failures.
        if ($baseException.HResult -eq -2147024894) { return $null }
        throw
    }
}

try {
    $service = New-Object -ComObject Schedule.Service
    $service.Connect()
    $folder = $service.GetFolder('\')
    $existing = Find-Task $folder $TaskName
    $legacyDisabled = $false
    if ($Action -eq 'enable') {
        if (!(Test-Path -LiteralPath $Executable -PathType Leaf)) { throw 'Tool executable does not exist.' }
        if (!(Test-Path -LiteralPath $WorkingDirectory -PathType Container)) { throw 'Tool working directory does not exist.' }
        $sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
        $task = $service.NewTask(0)
        $task.RegistrationInfo.Description = 'BlackShark cooler: start continuous thermal control in the tray after user logon.'
        $task.Principal.UserId = $sid
        $task.Principal.LogonType = 3 # TASK_LOGON_INTERACTIVE_TOKEN: no stored password
        $task.Principal.RunLevel = 1 # TASK_RUNLEVEL_HIGHEST: temperature reader needs elevation
        $task.Settings.Enabled = $true
        $task.Settings.MultipleInstances = 2 # TASK_INSTANCES_IGNORE_NEW
        $task.Settings.DisallowStartIfOnBatteries = $false
        $task.Settings.StopIfGoingOnBatteries = $false
        $task.Settings.StartWhenAvailable = $true
        $task.Settings.ExecutionTimeLimit = 'PT0S'
        $trigger = $task.Triggers.Create(9) # TASK_TRIGGER_LOGON
        $trigger.Enabled = $true
        $trigger.UserId = $sid
        $trigger.Delay = 'PT15S'
        $exec = $task.Actions.Create(0) # TASK_ACTION_EXEC
        $exec.Path = [IO.Path]::GetFullPath($Executable)
        $exec.Arguments = '--tray'
        $exec.WorkingDirectory = [IO.Path]::GetFullPath($WorkingDirectory)
        $null = $folder.RegisterTaskDefinition($TaskName, $task, 6, $sid, $null, 3, $null)
        if ($TaskName -eq 'MiniToolboxBlackSharkCooler') {
            $legacy = Find-Task $folder 'BlackSharkCustomController'
            if ($null -ne $legacy -and [bool]$legacy.Enabled) {
                $legacyUser = $legacy.Definition.Principal.UserId
                if ($legacyUser -like 'S-1-*') { $legacySid = $legacyUser }
                else {
                    $legacyAccount = New-Object Security.Principal.NTAccount($legacyUser)
                    $legacySid = $legacyAccount.Translate([Security.Principal.SecurityIdentifier]).Value
                }
                if ($legacySid -eq $sid) {
                    $legacy.Enabled = $false
                    $legacyDisabled = $true
                }
            }
        }
    } elseif ($Action -eq 'disable' -and $null -ne $existing) {
        $folder.DeleteTask($TaskName, 0)
    }
    $registered = Find-Task $folder $TaskName
    $isEnabled = $null -ne $registered -and [bool]$registered.Enabled -and [bool]$registered.Definition.Settings.Enabled
    $result = @{ ok = $true; enabled = $isEnabled; exists = ($null -ne $registered); legacyDisabled = $legacyDisabled }
    if ($null -ne $registered) {
        $definition = $registered.Definition
        $result.executable = $definition.Actions.Item(1).Path
        $result.arguments = $definition.Actions.Item(1).Arguments
        $result.workingDirectory = $definition.Actions.Item(1).WorkingDirectory
        $result.runLevel = [int]$definition.Principal.RunLevel
        $result.userId = $definition.Principal.UserId
        $result.triggerType = [int]$definition.Triggers.Item(1).Type
        $result.delay = $definition.Triggers.Item(1).Delay
        $result.executionTimeLimit = $definition.Settings.ExecutionTimeLimit
    }
    $result | ConvertTo-Json -Compress
    exit 0
} catch {
    $exception = $_.Exception.GetBaseException()
    @{ ok = $false; enabled = $false; error = ($exception.Message + ' [HRESULT ' + $exception.HResult + ']') } | ConvertTo-Json -Compress
    exit 1
}
