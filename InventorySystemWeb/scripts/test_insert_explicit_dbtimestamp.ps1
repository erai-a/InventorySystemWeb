try {
    $connString = 'Provider=Microsoft.ACE.OLEDB.12.0;Data Source=C:\Users\shera\OneDrive\Documents\DSA\InventorySystemWeb\InventorySystemWeb\Database\InventorySystem_be.accdb;'
    $conn = New-Object System.Data.OleDb.OleDbConnection($connString)
    $conn.Open()
    $trans = $conn.BeginTransaction()
    $cmd = $conn.CreateCommand()
    $cmd.Transaction = $trans
    $cmd.CommandText = "INSERT INTO Products (product_name, category_id, supplier_id, price, stock_qty, reorder_level, date_added) VALUES (?,?,?,?,?,?,?)"

    $cmd.Parameters.Add("?", [System.Data.OleDb.OleDbType]::VarWChar, 255).Value = "qqq"
    $cmd.Parameters.Add("?", [System.Data.OleDb.OleDbType]::Integer).Value = 1
    $cmd.Parameters.Add("?", [System.Data.OleDb.OleDbType]::Integer).Value = 1
    $cmd.Parameters.Add("?", [System.Data.OleDb.OleDbType]::Decimal).Value = [decimal]12.0
    $cmd.Parameters.Add("?", [System.Data.OleDb.OleDbType]::Integer).Value = 123
    $cmd.Parameters.Add("?", [System.Data.OleDb.OleDbType]::Integer).Value = 12
    $cmd.Parameters.Add("?", [System.Data.OleDb.OleDbType]::DBTimeStamp).Value = [DateTime]::Now

    $cmd.ExecuteNonQuery() | Out-Null
    $trans.Rollback()
    $conn.Close()
    Write-Output "OK"
} catch {
    Write-Output "ERROR:"
    Write-Output $_.Exception.Message
    if ($_.Exception.InnerException) { Write-Output $_.Exception.InnerException.Message }
    exit 1
}
