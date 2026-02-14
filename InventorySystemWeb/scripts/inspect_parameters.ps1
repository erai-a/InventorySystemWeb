try {
    $connString = 'Provider=Microsoft.ACE.OLEDB.12.0;Data Source=C:\Users\shera\OneDrive\Documents\DSA\InventorySystemWeb\InventorySystemWeb\Database\InventorySystem_be.accdb;'
    $conn = New-Object System.Data.OleDb.OleDbConnection($connString)
    $conn.Open()
    $cmd = $conn.CreateCommand()
    $cmd.CommandText = "INSERT INTO Products (product_name, category_id, supplier_id, price, stock_qty, reorder_level, date_added) VALUES (?,?,?,?,?,?,?)"

    $p1 = $cmd.Parameters.AddWithValue("?", "qqq")
    $p2 = $cmd.Parameters.AddWithValue("?", [int]1)
    $p3 = $cmd.Parameters.AddWithValue("?", [int]1)
    $p4 = $cmd.Parameters.AddWithValue("?", [decimal]12.0)
    $p5 = $cmd.Parameters.AddWithValue("?", [int]123)
    $p6 = $cmd.Parameters.AddWithValue("?", [int]12)
    $p7 = $cmd.Parameters.AddWithValue("?", [DateTime]::Now)

    $params = @($p1,$p2,$p3,$p4,$p5,$p6,$p7)
    $i=0
    foreach($p in $params) {
        $i++
        $valType = if($p.Value -ne $null){ $p.Value.GetType().FullName } else { '<null>' }
        $dbType = $p.DbType
        $oleType = $p.OleDbType
        Write-Output ("Param {0}: ValueType={1}, DbType={2}, OleDbType={3}" -f $i, $valType, $dbType, $oleType)
    }

    $conn.Close()
} catch {
    Write-Output "ERROR:"
    Write-Output $_.Exception.Message
    if ($_.Exception.InnerException) { Write-Output $_.Exception.InnerException.Message }
    exit 1
}
