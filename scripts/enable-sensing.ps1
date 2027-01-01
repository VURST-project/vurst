param([switch]$Disable)
$ErrorActionPreference='Stop'
$root=(Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$manifest=Join-Path $root 'Packages/manifest.json'
$data=Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json
if($Disable) {
    foreach($name in @('com.vurst.service-sensing','com.github.homuler.mediapipe','com.unity.modules.assetbundle')){
        if($name -eq 'com.unity.modules.assetbundle'){continue}
        $data.dependencies.PSObject.Properties.Remove($name)
    }
} else {
    $cache=Join-Path $root 'ThirdPartyCache'
    $models=Join-Path $root 'Assets/StreamingAssets/Models'
    New-Item -ItemType Directory -Force $cache,$models | Out-Null
    function Get-Asset([string]$Name,[string]$Url,[string]$Hash) {
        $file=Join-Path $cache $Name
        if(!(Test-Path -LiteralPath $file)){
            $pending="$file.$([guid]::NewGuid()).download"
            Invoke-WebRequest -Uri $Url -OutFile $pending
            if((Get-FileHash -LiteralPath $pending -Algorithm SHA256).Hash -ne $Hash){throw "Checksum mismatch: $Name"}
            Move-Item -LiteralPath $pending -Destination $file
        }
        if((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $Hash){throw "Checksum mismatch: $Name"}
        return $file
    }
    $null=Get-Asset 'com.github.homuler.mediapipe-0.16.3.tgz' 'https://github.com/homuler/MediaPipeUnityPlugin/releases/download/v0.16.3/com.github.homuler.mediapipe-0.16.3.tgz' 'CC3E77A219E0B99618AE3BE64C31A566197DEEDC69C1E136ACF52D65D7CF2E79'
    $face=Get-Asset 'face_landmarker.task' 'https://storage.googleapis.com/mediapipe-models/face_landmarker/face_landmarker/float16/1/face_landmarker.task' '64184E229B263107BC2B804C6625DB1341FF2BB731874B0BCC2FE6544E0BC9FF'
    $hand=Get-Asset 'hand_landmarker.task' 'https://storage.googleapis.com/mediapipe-models/hand_landmarker/hand_landmarker/float16/1/hand_landmarker.task' 'FBC2A30080C3C557093B5DDFC334698132EB341044CCEE322CCF8BCF3607CDE1'
    $pose=Get-Asset 'pose_landmarker_lite.task' 'https://storage.googleapis.com/mediapipe-models/pose_landmarker/pose_landmarker_lite/float16/1/pose_landmarker_lite.task' '59929E1D1EE95287735DDD833B19CF4AC46D29BC7AFDDBBF6753C459690D574A'
    foreach($file in @($face,$hand,$pose)){
        $target=Join-Path $models ([IO.Path]::GetFileName($file))
        if(Test-Path -LiteralPath $target){
            if((Get-FileHash -LiteralPath $file).Hash -ne (Get-FileHash -LiteralPath $target).Hash){throw "Existing local model differs: $target"}
        } else { Copy-Item -LiteralPath $file -Destination $target }
    }
    $data.dependencies | Add-Member -Force NoteProperty 'com.github.homuler.mediapipe' 'file:../ThirdPartyCache/com.github.homuler.mediapipe-0.16.3.tgz'
    $data.dependencies | Add-Member -Force NoteProperty 'com.vurst.service-sensing' 'https://github.com/VURST-project/service-sensing.git#2472f6d14523d850852f5bce001eb65ce1952067'
    $data.dependencies | Add-Member -Force NoteProperty 'com.unity.modules.assetbundle' '1.0.0'
}
$data | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath $manifest -Encoding UTF8
Write-Output 'Local manifest updated. Reopen Unity to resolve packages. Do not commit the enabled manifest/lockfile or distribute downloaded artifacts.'
