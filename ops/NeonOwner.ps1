# Assistente local. A credencial permanece no processo e nunca entra nos argumentos de dotnet.
function Read-PrivateText([string]$Prompt) {
    $value = Read-Host $Prompt -AsSecureString
    return [System.Net.NetworkCredential]::new('', $value).Password
}

function Confirm-NeonHost([string]$ServerName) {
    if ($ServerName -notmatch '^[a-z0-9-]+(?:\.[a-z0-9-]+)*\.neon\.tech$') {
        throw [System.IO.InvalidDataException]::new('Servidor invalido. Use a opcao 3 depois de clicar em Copy no Neon.')
    }
}

function ConvertTo-NeonOwnerUrl([string]$Text) {
    $text = $Text.Trim()
    if (!$text) { throw [System.IO.InvalidDataException]::new('Nada foi colado. Tente o botao direito do mouse ou use a opcao 2.') }
    $text = ($text -replace '^(?:psql(?:\.exe)?\s+(?:-d\s+)?|(?:DATABASE_URL|ConnectionStrings__DefaultConnection)\s*=\s*)', '').Trim()
    if ($text.Length -ge 2 -and $text[0] -in @('"', "'") -and $text[-1] -eq $text[0]) {
        $text = $text.Substring(1, $text.Length - 2).Trim()
    }
    if ($text -match '^https?://') { throw [System.IO.InvalidDataException]::new('Este e um link do navegador. Use Neon > Connect > Connection string.') }
    if ($text -match '^[a-z ]+\s*=') {
        try {
            $builder = New-Object System.Data.Common.DbConnectionStringBuilder
            $builder.set_ConnectionString($text)
            $fields = @{}
            foreach ($key in $builder.get_Keys()) { $fields[($key -replace ' ', '')] = $builder[$key] }
        } catch { throw [System.IO.InvalidDataException]::new('Formato Npgsql invalido. Use a opcao 2.') }
        $server = $fields['Host']
        $role = $fields['Username']
        if (!$role) { $role = $fields['UserId'] }
        $database = $fields['Database']
        $password = $fields['Password']
        if ($fields['Port'] -and $fields['Port'] -ne '5432') { throw [System.IO.InvalidDataException]::new('Confira a porta 5432 no Neon.') }
        if ($fields['SslMode'] -and $fields['SslMode'] -notmatch '^(require|verify-?full|verify-?ca)$') {
            throw [System.IO.InvalidDataException]::new('Use uma conexao com SSL habilitado.')
        }
    } else {
        if ($text -notmatch '^postgres(?:ql)?://([^:@/\s]+):([^@\s]*)@([^:/\s]+)(?::5432)?/([^?#/\s]+)(?:\?([^#\s]*))?$') {
            throw [System.IO.InvalidDataException]::new('Formato nao reconhecido. Copie a URL inteira ou use a opcao 2.')
        }
        $role = $Matches[1]
        $password = [Uri]::UnescapeDataString($Matches[2])
        $server = $Matches[3]
        $database = $Matches[4]
        $query = $Matches[5]
        if ($query -match '(^|&)sslmode=(disable|allow|prefer)(&|$)') { throw [System.IO.InvalidDataException]::new('Use uma conexao com SSL habilitado.') }
    }
    if ($role -cne 'cf_web') { throw [System.IO.InvalidDataException]::new('Usuario incorreto. Em Connect, mude Role para cf_web e copie novamente.') }
    if ($database -cne 'neondb') { throw [System.IO.InvalidDataException]::new('Banco incorreto. Em Connect, selecione Database = neondb.') }
    Confirm-NeonHost $server
    if (!$password -or $password -match '^(\*+|<[^>]+>|\u2022+)$') { throw [System.IO.InvalidDataException]::new('A senha esta vazia ou oculta. Use Copy no Neon ou a opcao 2.') }
    return 'postgresql://cf_web:' + [Uri]::EscapeDataString($password) + '@' + $server + '/neondb?sslmode=require&channel_binding=require'
}

if ($MyInvocation.InvocationName -eq '.') { return }
$ErrorActionPreference = 'Stop'
try {
    Write-Host '1 - Colar a conexao do Neon (Enter)'
    Write-Host '2 - Informar servidor e senha de cf_web separadamente'
    Write-Host '3 - Ler a conexao copiada com o botao Copy do Neon'
    do {
        $option = Read-Host 'Escolha 1, 2 ou 3'
        try {
            if ($option -eq '2') {
                $serverName = (Read-PrivateText 'Servidor do Neon (somente o nome terminado em .neon.tech)').Trim()
                Confirm-NeonHost $serverName
                $secret = Read-PrivateText 'Senha do banco de cf_web'
                $raw = 'postgresql://cf_web:' + [Uri]::EscapeDataString($secret) + '@' + $serverName + '/neondb'
            } elseif ($option -eq '3') {
                $raw = Get-Clipboard -Raw
            } else {
                $raw = Read-PrivateText 'Cole a conexao do Neon (fica oculta)'
            }
            $env:ConnectionStrings__DefaultConnection = ConvertTo-NeonOwnerUrl $raw
            break
        } catch [System.IO.InvalidDataException] {
            Write-Host $_.Exception.Message
        } catch {
            Write-Host 'Falha de leitura. Confira os campos.'
        }
    } while ($true)

    $env:PrivateAccess__OwnerId = [guid]::NewGuid().ToString()
    Write-Host 'Formato aceito. Agora crie seu login pessoal com senha de 12 a 128 caracteres.'
    Write-Host ('Guarde o identificador desta tentativa: ' + $env:PrivateAccess__OwnerId)
    dotnet CuidadosFinanceiros.Web.dll owner-create
    if ($LASTEXITCODE -ne 0) { Write-Host 'A conta nao foi criada. Confira a mensagem acima.'; exit 1 }
    Write-Host ('Sucesso! No Render use PrivateAccess__OwnerId = ' + $env:PrivateAccess__OwnerId)
} catch {
    Write-Host 'Nao foi possivel executar o assistente. Confira a instalacao do .NET e a pasta do pacote.'
    exit 1
} finally {
    $env:ConnectionStrings__DefaultConnection = $null
}
