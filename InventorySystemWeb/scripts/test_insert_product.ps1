try {
    $connString = 'Provider=Microsoft.ACE.OLEDB.12.0;Data Source=C:\Users\shera\OneDrive\Documents\DSA\InventorySystemWeb\InventorySystemWeb\Database\InventorySystem_be.accdb;'
    $conn = New-Object System.Data.OleDb.OleDbConnection($connString)
    $conn.Open()
    $trans = $conn.BeginTransaction()
    $cmd = $conn.CreateCommand()
    $cmd.Transaction = $trans
    $cmd.CommandText = "INSERT INTO Products (product_name, category_id, supplier_id, price, stock_qty, reorder_level, date_added) VALUES (?,?,?,?,?,?,?)"
    $cmd.Parameters.AddWithValue("?", "qqq") | Out-Null
    $cmd.Parameters.AddWithValue("?", [int]1) | Out-Null
    $cmd.Parameters.AddWithValue("?", [int]1) | Out-Null
    $cmd.Parameters.AddWithValue("?", [decimal]12.0) | Out-Null
    $cmd.Parameters.AddWithValue("?", [int]123) | Out-Null
    $cmd.Parameters.AddWithValue("?", [int]12) | Out-Null
    $cmd.Parameters.AddWithValue("?", [DateTime]::Now) | Out-Null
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
