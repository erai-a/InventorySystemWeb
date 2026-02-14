try {
    $connString = 'Provider=Microsoft.ACE.OLEDB.12.0;Data Source=C:\Users\shera\OneDrive\Documents\DSA\InventorySystemWeb\InventorySystemWeb\Database\InventorySystem_be.accdb;'
    $conn = New-Object System.Data.OleDb.OleDbConnection($connString)
    $conn.Open()
    $cmd = $conn.CreateCommand()
    $cmd.CommandText = "SELECT TOP 1 * FROM Products"
    $dr = $cmd.ExecuteReader()
    $schema = $dr.GetSchemaTable()
    if ($schema -eq $null) {
        Write-Output "<no schema>"
    } else {
        foreach ($row in $schema.Rows) {
            Write-Output ($row['ColumnName'] + ':' + $row['DataType'])
        }
    }
    $dr.Close()
    $conn.Close()
} catch {
    Write-Output "ERROR:"
    Write-Output $_.Exception.Message
    if ($_.Exception.InnerException) { Write-Output $_.Exception.InnerException.Message }
    exit 1
}
