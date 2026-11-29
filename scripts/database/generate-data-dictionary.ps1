<#
.SYNOPSIS
  يولّد قاموس البيانات (docs/database/data-dictionary.md) من قاعدة البيانات نفسها.

.DESCRIPTION
  يقرأ من القاعدة مباشرة: وصف كل schema وجدول وعمود (MS_Description، المأخوذ من تعليقات الكود)،
  والأنواع والمفاتيح والفهارس وقيود CHECK والعلاقات، ويرسم مخطط علاقات (Mermaid) لكل وحدة.
  القاموس إذن صورة مطابقة للقاعدة الحقيقية لا وثيقة تُكتب يدوياً وتتقادم.
  يُعاد تشغيله بعد أي Migration.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts/database/generate-data-dictionary.ps1
  powershell -File scripts/database/generate-data-dictionary.ps1 -Server . -Database SmartRep
#>
param(
    [string]$Server = ".",
    [string]$Database = "SmartRep",
    [string]$Output = (Join-Path $PSScriptRoot "..\..\docs\database\data-dictionary.md")
)

$ErrorActionPreference = "Stop"

function Invoke-Query([System.Data.SqlClient.SqlConnection]$Connection, [string]$Sql) {
    $command = $Connection.CreateCommand()
    $command.CommandText = $Sql
    $table = New-Object System.Data.DataTable
    $table.Load($command.ExecuteReader())
    return ,$table
}

function Format-Cell([object]$Value) {
    if ($Value -is [System.DBNull] -or $null -eq $Value) { return "" }
    return ([string]$Value).Replace("|", "\|").Replace("`r", " ").Replace("`n", " ")
}

$connection = New-Object System.Data.SqlClient.SqlConnection "Server=$Server;Database=$Database;Integrated Security=True;TrustServerCertificate=True"
$connection.Open()
try {
    $schemas = Invoke-Query $connection @"
SELECT s.name AS SchemaName, CAST(ep.value AS nvarchar(4000)) AS Description
FROM sys.schemas s
LEFT JOIN sys.extended_properties ep ON ep.class = 3 AND ep.major_id = s.schema_id AND ep.name = N'MS_Description'
WHERE s.name <> N'hangfire' AND EXISTS (SELECT 1 FROM sys.tables t WHERE t.schema_id = s.schema_id)
ORDER BY CASE s.name WHEN N'org' THEN 1 WHEN N'identity' THEN 2 WHEN N'gov' THEN 3 WHEN N'notify' THEN 4 WHEN N'catalog' THEN 5
    WHEN N'crm' THEN 6 WHEN N'planning' THEN 7 WHEN N'field' THEN 8 WHEN N'inv' THEN 9 WHEN N'sales' THEN 10
    WHEN N'dist' THEN 11 WHEN N'profit' THEN 12 WHEN N'erp' THEN 13 ELSE 99 END;
"@

    $tables = Invoke-Query $connection @"
SELECT s.name AS SchemaName, t.name AS TableName, CAST(ep.value AS nvarchar(4000)) AS Description,
       t.ledger_type_desc AS Ledger,
       (SELECT SUM(p.rows) FROM sys.partitions p WHERE p.object_id = t.object_id AND p.index_id IN (0, 1)) AS RowsCount
FROM sys.tables t
JOIN sys.schemas s ON s.schema_id = t.schema_id
LEFT JOIN sys.extended_properties ep ON ep.class = 1 AND ep.major_id = t.object_id AND ep.minor_id = 0 AND ep.name = N'MS_Description'
WHERE s.name <> N'hangfire'
ORDER BY s.name, CASE WHEN t.name LIKE N'\_\_%' ESCAPE N'\' OR t.name = N'OutboxMessages' THEN 1 ELSE 0 END, t.name;
"@

    $columns = Invoke-Query $connection @"
SELECT s.name AS SchemaName, t.name AS TableName, c.column_id AS ColumnId, c.name AS ColumnName,
       ty.name + CASE
           WHEN ty.name IN (N'nvarchar', N'nchar') THEN N'(' + CASE WHEN c.max_length = -1 THEN N'max' ELSE CAST(c.max_length / 2 AS nvarchar(10)) END + N')'
           WHEN ty.name IN (N'varchar', N'char', N'varbinary', N'binary') THEN N'(' + CASE WHEN c.max_length = -1 THEN N'max' ELSE CAST(c.max_length AS nvarchar(10)) END + N')'
           WHEN ty.name IN (N'decimal', N'numeric') THEN N'(' + CAST(c.precision AS nvarchar(5)) + N',' + CAST(c.scale AS nvarchar(5)) + N')'
           WHEN ty.name IN (N'datetime2', N'time', N'datetimeoffset') THEN N'(' + CAST(c.scale AS nvarchar(5)) + N')'
           ELSE N'' END AS DataType,
       c.is_nullable AS IsNullable, c.is_hidden AS IsHidden,
       CASE WHEN EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.indexes i ON i.object_id = ic.object_id AND i.index_id = ic.index_id
                         WHERE i.is_primary_key = 1 AND ic.object_id = c.object_id AND ic.column_id = c.column_id) THEN 1 ELSE 0 END AS IsPrimaryKey,
       (SELECT TOP (1) rs.name + N'.' + rt.name FROM sys.foreign_key_columns fkc
          JOIN sys.tables rt ON rt.object_id = fkc.referenced_object_id JOIN sys.schemas rs ON rs.schema_id = rt.schema_id
        WHERE fkc.parent_object_id = c.object_id AND fkc.parent_column_id = c.column_id) AS ReferencedTable,
       CAST(ep.value AS nvarchar(4000)) AS Description
FROM sys.columns c
JOIN sys.tables t ON t.object_id = c.object_id
JOIN sys.schemas s ON s.schema_id = t.schema_id
JOIN sys.types ty ON ty.user_type_id = c.user_type_id
LEFT JOIN sys.extended_properties ep ON ep.class = 1 AND ep.major_id = c.object_id AND ep.minor_id = c.column_id AND ep.name = N'MS_Description'
WHERE s.name <> N'hangfire'
ORDER BY s.name, t.name, c.column_id;
"@

    $checks = Invoke-Query $connection @"
SELECT s.name AS SchemaName, t.name AS TableName, cc.name AS ConstraintName, cc.definition AS Definition
FROM sys.check_constraints cc
JOIN sys.tables t ON t.object_id = cc.parent_object_id
JOIN sys.schemas s ON s.schema_id = t.schema_id
ORDER BY s.name, t.name, cc.name;
"@

    $indexes = Invoke-Query $connection @"
SELECT s.name AS SchemaName, t.name AS TableName, i.name AS IndexName, i.is_unique AS IsUnique, i.filter_definition AS FilterDefinition,
       STUFF((SELECT N', ' + c.name FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
              WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.is_included_column = 0
              ORDER BY ic.key_ordinal FOR XML PATH(N'')), 1, 2, N'') AS KeyColumns
FROM sys.indexes i
JOIN sys.tables t ON t.object_id = i.object_id
JOIN sys.schemas s ON s.schema_id = t.schema_id
WHERE s.name <> N'hangfire' AND i.type > 0 AND i.is_primary_key = 0
ORDER BY s.name, t.name, i.name;
"@

    $foreignKeys = Invoke-Query $connection @"
SELECT ps.name AS SchemaName, pt.name AS ChildTable, rs.name AS ParentSchema, rt.name AS ParentTable,
       MIN(pc.name) AS ColumnName, MAX(CAST(pc.is_nullable AS int)) AS IsOptional, fk.delete_referential_action_desc AS OnDelete
FROM sys.foreign_keys fk
JOIN sys.foreign_key_columns fkc ON fkc.constraint_object_id = fk.object_id
JOIN sys.tables pt ON pt.object_id = fk.parent_object_id JOIN sys.schemas ps ON ps.schema_id = pt.schema_id
JOIN sys.tables rt ON rt.object_id = fk.referenced_object_id JOIN sys.schemas rs ON rs.schema_id = rt.schema_id
JOIN sys.columns pc ON pc.object_id = fkc.parent_object_id AND pc.column_id = fkc.parent_column_id
WHERE ps.name <> N'hangfire'
GROUP BY ps.name, pt.name, rs.name, rt.name, fk.name, fk.delete_referential_action_desc
ORDER BY ps.name, pt.name;
"@
}
finally {
    $connection.Close()
}

$md = New-Object System.Text.StringBuilder
$null = $md.AppendLine("# قاموس البيانات")
$null = $md.AppendLine()
$null = $md.AppendLine("> مولَّد آلياً من قاعدة البيانات بالسكربت ``scripts/database/generate-data-dictionary.ps1`` بتاريخ $(Get-Date -Format 'yyyy-MM-dd'). لا يُعدَّل يدوياً:")
$null = $md.AppendLine("> الأوصاف تُكتب تعليقات ``///`` في الكود، وتنقلها مزامنة التوثيق إلى القاعدة بعد كل Migration، ثم يُعاد توليد هذا الملف.")
$null = $md.AppendLine()
$columnCount = ($columns | Where-Object { -not $_.IsHidden }).Count
$null = $md.AppendLine("| الوحدات (schemas) | الجداول | الأعمدة | قيود CHECK | الفهارس | العلاقات |")
$null = $md.AppendLine("|---|---|---|---|---|---|")
$null = $md.AppendLine("| $($schemas.Rows.Count) | $($tables.Rows.Count) | $columnCount | $($checks.Rows.Count) | $($indexes.Rows.Count) | $($foreignKeys.Rows.Count) |")
$null = $md.AppendLine()
$null = $md.AppendLine("## الفهرس")
$null = $md.AppendLine()
foreach ($schema in $schemas.Rows) {
    $count = ($tables | Where-Object { $_.SchemaName -eq $schema.SchemaName }).Count
    $noun = if ($count -ge 3 -and $count -le 10) { "جداول" } elseif ($count -eq 2) { "جدولان" } else { "جدولاً" }
    $null = $md.AppendLine("- [``$($schema.SchemaName)``](#schema-$($schema.SchemaName)) — $(Format-Cell $schema.Description) ($count $noun)")
}

foreach ($schema in $schemas.Rows) {
    $name = $schema.SchemaName
    $null = $md.AppendLine()
    $null = $md.AppendLine("<a id=`"schema-$name`"></a>")
    $null = $md.AppendLine()
    $null = $md.AppendLine("## ``$name``")
    $null = $md.AppendLine()
    $null = $md.AppendLine((Format-Cell $schema.Description))

    $relations = $foreignKeys | Where-Object { $_.SchemaName -eq $name -and $_.ParentSchema -eq $name }
    if ($relations) {
        $null = $md.AppendLine()
        $null = $md.AppendLine('```mermaid')
        $null = $md.AppendLine("erDiagram")
        foreach ($fk in $relations) {
            $cardinality = if ($fk.IsOptional -eq 1) { "|o--o{" } else { "||--o{" }
            $null = $md.AppendLine("    $($fk.ParentTable) $cardinality $($fk.ChildTable) : `"$($fk.ColumnName)`"")
        }
        $null = $md.AppendLine('```')
    }

    foreach ($table in ($tables | Where-Object { $_.SchemaName -eq $name })) {
        $tableName = $table.TableName
        $null = $md.AppendLine()
        $title = "### ``$name.$tableName``"
        if ($table.Ledger -eq "APPEND_ONLY_LEDGER_TABLE") { $title += " (Ledger للإضافة فقط)" }
        $null = $md.AppendLine($title)
        $null = $md.AppendLine()
        $null = $md.AppendLine("$(Format-Cell $table.Description) — عدد السطور الحالي: $($table.RowsCount)")
        $null = $md.AppendLine()
        $null = $md.AppendLine("| العمود | النوع | فارغ؟ | مفتاح | الوصف |")
        $null = $md.AppendLine("|---|---|---|---|---|")
        foreach ($column in ($columns | Where-Object { $_.SchemaName -eq $name -and $_.TableName -eq $tableName })) {
            $key = if ($column.IsPrimaryKey -eq 1) { "PK" } elseif (-not ($column.ReferencedTable -is [System.DBNull])) { "FK → $($column.ReferencedTable)" } else { "" }
            $nullable = if ($column.IsNullable) { "نعم" } else { "لا" }
            $hidden = if ($column.IsHidden) { " (مخفي)" } else { "" }
            $null = $md.AppendLine("| ``$($column.ColumnName)``$hidden | $($column.DataType) | $nullable | $key | $(Format-Cell $column.Description) |")
        }

        $tableChecks = $checks | Where-Object { $_.SchemaName -eq $name -and $_.TableName -eq $tableName }
        $tableIndexes = $indexes | Where-Object { $_.SchemaName -eq $name -and $_.TableName -eq $tableName }
        if ($tableChecks -or $tableIndexes) {
            $null = $md.AppendLine()
            foreach ($check in $tableChecks) { $null = $md.AppendLine("- قيد ``$($check.ConstraintName)``: ``$(Format-Cell $check.Definition)``") }
            foreach ($index in $tableIndexes) {
                $kind = if ($index.IsUnique) { "فهرس فريد" } else { "فهرس" }
                $filter = if ($index.FilterDefinition -is [System.DBNull]) { "" } else { " حيث ``$(Format-Cell $index.FilterDefinition)``" }
                $null = $md.AppendLine("- $kind ``$($index.IndexName)`` على ($($index.KeyColumns))$filter")
            }
        }
    }
}

$fullPath = [System.IO.Path]::GetFullPath($Output)
[System.IO.Directory]::CreateDirectory([System.IO.Path]::GetDirectoryName($fullPath)) | Out-Null
[System.IO.File]::WriteAllText($fullPath, $md.ToString(), (New-Object System.Text.UTF8Encoding $false))
Write-Output "Data dictionary written: $fullPath ($($tables.Rows.Count) tables, $columnCount columns)"
