try {
    $connString = 'Provider=Microsoft.ACE.OLEDB.12.0;Data Source=C:\Users\shera\OneDrive\Documents\DSA\InventorySystemWeb\InventorySystemWeb\Database\InventorySystem_be.accdb;'
    $conn = New-Object System.Data.OleDb.OleDbConnection($connString)
    $conn.Open()
    $trans = $conn.BeginTransaction()
    $cmd = $conn.CreateCommand()
    $cmd.Transaction = $trans
    $date = [DateTime]::Now.ToString('MM/dd/yyyy HH:mm:ss')
    # Access date literals use #
    $cmd.CommandText = "INSERT INTO Products (product_name, category_id, supplier_id, price, stock_qty, reorder_level, date_added) VALUES ('qqq',1,1,12,123,12,#" + $date + "#)"
    Write-Output $cmd.CommandText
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
