#!/usr/bin/env python3
"""ECMA-335 方法签名转储器（dnfile 缺依赖时的手写解析器）。
用法: python3 sigdump.py <dll> [TypeName ...]
"""
import sys, logging
import dnfile
logging.disable(logging.CRITICAL)

PRIM = {
    0x01:'void',0x02:'bool',0x03:'char',0x04:'sbyte',0x05:'byte',
    0x06:'short',0x07:'ushort',0x08:'int',0x09:'uint',0x0a:'long',
    0x0b:'ulong',0x0c:'float',0x0d:'double',0x0e:'string',
    0x18:'IntPtr',0x19:'UIntPtr',0x1c:'object',0x16:'TypedRef',
}

class SigReader:
    def __init__(self, blob):
        self.b = bytes(blob); self.i = 0
    def byte(self):
        v = self.b[self.i]; self.i += 1; return v
    def comp_u32(self):
        x = self.byte()
        if x & 0x80 == 0: return x
        if x & 0xC0 == 0x80: return ((x & 0x3F) << 8) | self.byte()
        return ((x & 0x1F) << 24) | (self.byte() << 16) | (self.byte() << 8) | self.byte()
    def type(self, depth=0):
        if depth > 12: return '?'
        while self.i < len(self.b) and self.b[self.i] in (0x1f,0x20,0x41,0x45):
            self.byte(); self.comp_u32()  # custom modifier + type token
        if self.i >= len(self.b): return '?'
        e = self.byte()
        if e in PRIM: return PRIM[e]
        if e == 0x0f: return self.type(depth+1) + '*'       # PTR
        if e == 0x10: return self.type(depth+1) + '&'       # BYREF
        if e in (0x11,0x12):                                # VALUETYPE/CLASS -> TypeDefOrRef token
            tok = self.comp_u32(); return f'T(0x{tok:x})'
        if e == 0x13: return '!!' + str(self.comp_u32())    # VAR (type param)
        if e == 0x1e: return '!' + str(self.comp_u32())     # MVAR (method param)
        if e == 0x1d: return self.type(depth+1) + '[]'      # SZARRAY
        if e == 0x14:                                       # ARRAY
            t = self.type(depth+1); rank = self.comp_u32()
            ns = self.comp_u32(); sizes = [self.comp_u32() for _ in range(ns)]
            nl = self.comp_u32(); los = [self.comp_u32() for _ in range(nl)]
            return t + '[' + ','.join('' for _ in range(rank)) + ']'
        if e == 0x15:                                       # GENERICINST
            self.byte()  # VALUETYPE/CLASS marker
            t = self.type(depth+1); n = self.comp_u32()
            args = [self.type(depth+1) for _ in range(min(n,16))]
            return t + '<' + ','.join(args) + '>'
        if e == 0x1b:                                       # FNPTR (skip nested sig)
            return 'fnptr'
        return f'0x{e:02x}'

def parse_method_sig(blob):
    r = SigReader(blob)
    flags = r.byte()
    has_this = bool(flags & 0x20)
    if flags & 0x10: r.comp_u32()  # generic param count
    pcount = r.comp_u32()
    ret = r.type()
    params = [r.type() for _ in range(min(pcount, 32))]
    prefix = 'instance ' if has_this else 'static '
    return f'{prefix}{ret} ({",".join(params)})'

def resolve_token(pe, coded):
    """TypeDefOrRef coded index -> name. coded = (tag << 2) | rid"""
    tag = coded & 3; rid = coded >> 2
    try:
        if tag == 0: row = pe.net.mdtables.TypeDef.rows[rid-1]
        elif tag == 1: row = pe.net.mdtables.TypeRef.rows[rid-1]
        elif tag == 2: row = pe.net.mdtables.TypeSpec.rows[rid-1]
        else: return f'Tok(0x{coded:x})'
        return str(row.TypeName.value)
    except Exception:
        return f'Tok(0x{coded:x})'

def main():
    dll = sys.argv[1]
    wanted = set(sys.argv[2:])
    pe = dnfile.dnPE(dll)
    blobheap = pe.net.blobs
    for td in pe.net.mdtables.TypeDef.rows:
        ns = str(td.TypeNamespace.value); name = str(td.TypeName.value)
        full = f'{ns}.{name}'
        if wanted and not (name in wanted or full in wanted):
            continue
        print(f'== {full} ==')
        for mi in td.MethodList:
            m = mi.row
            mname = str(m.Name.value)
            try:
                blob = m.Signature.value
                sig = parse_method_sig(blob)
            except Exception as ex:
                sig = f'<sig err {ex}>'
            print(f'  {mname} : {sig}')
        for fi in td.FieldList:
            f = fi.row
            print(f'  field {str(f.Name.value)}')

if __name__ == '__main__':
    main()
