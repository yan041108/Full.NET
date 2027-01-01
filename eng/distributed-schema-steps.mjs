import { createHash } from 'node:crypto'
import { readFileSync, readdirSync, writeFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import { join } from 'node:path'

// 探针仅携带步骤摘要和预设归属。迁移执行器会用实际嵌入 SQL 再算一次，防止清单过期。
const root = fileURLToPath(new URL('../src/BuildingBlocks/', import.meta.url))
const source = join(root, 'Full.NET.Migrations.DbUp')
const read = path => readFileSync(join(source, path), 'utf8').replaceAll('\r\n', '\n')
const owners = new Map(read('Baselines/TableOwners.txt').trim().split('\n').map(line => line.split(' ')))
function owner(table) {
  if (!owners.has(table)) throw new Error('未登记的表 ' + table)
  return owners.get(table)
}
for (const provider of ['TiDb', 'OceanBase']) {
  const folder = 'Migrations/' + provider
  const files = ['Baselines/' + provider + '.sql',
    ...readdirSync(join(source, folder)).filter(file => file.endsWith('.sql')).sort().map(file => folder + '/' + file)]
  const output = []
  for (const file of files) {
    output.push('[' + file.split('/').at(-1) + ']')
    const sql = read(file)
    if (!sql.startsWith('-- ') || !sql.endsWith(';\n')) throw new Error(file)
    for (const step of sql.slice(sql.indexOf('\n') + 1, -2).split(';\n')) {
      const hash = createHash('sha256').update(step).digest('hex').toUpperCase()
      if (file.startsWith('Migrations/')) {
        output.push(hash)
        continue
      }
      const table = step.startsWith('CREATE PROCEDURE fn_messaging_lock_producer(')
        ? 'fn_messaging_stream_ownership'
        : step.match(/^(?:CREATE TABLE|ALTER TABLE|INSERT INTO|CREATE TRIGGER \w+ BEFORE UPDATE ON) \x60?(fn_\w+)/)?.[1]
      const reference = step.match(/ REFERENCES \x60?(fn_\w+)/)?.[1]
      output.push([hash, owner(table), ...(reference ? [owner(reference)] : [])].join(' '))
    }
  }
  const target = join(root, 'Full.NET.Data.MySql', provider + '.steps')
  const content = output.join('\n') + '\n'
  if (process.argv.includes('--check')) {
    if (readFileSync(target, 'utf8').replaceAll('\r\n', '\n') !== content) throw new Error('迁移摘要清单已过期 ' + provider)
  } else writeFileSync(target, content)
}
