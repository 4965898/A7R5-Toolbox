"""Build relative edit records only from the two verified project references."""
import base64, json, sys, tempfile, zlib
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from r5core.format import DATA,P8,P15,REFERENCE,archive,codec,digest,hashes,require
from r5core.patches import targets

def open_member(path, buf, role):
    require(digest(path)==REFERENCE[role][1], "Unexpected reference")
    n=codec.decrypt_to(path,buf)["plaintext_bytes"]
    _,slots=archive(buf,n)
    return slots,hashes(buf,slots)

def create(main, rescue):
    with tempfile.TemporaryFile(dir='.') as src, tempfile.TemporaryFile(dir='.') as dest:
        a,base=open_member(rescue,src,"rescue")
        b,expected=open_member(main,dest,"main")
        require(a==b and base==targets()["main"]["expected"],"Unexpected 4.44 layout")
        changed={k:v for k,v in expected.items() if base[k]!=v}
        require(set(changed)=={P8,P15,'0701_part_image_sum/part_image.sum'},"Unexpected delta")
        edits={}
        for name in (P8,P15):
            pos,length,_=a[name]
            src.seek(pos)
            dest.seek(pos)
            before=src.read(length)
            after=dest.read(length)
            block=1024
            moves, rows=[], []
            index={hash(before[i:i+block]):i for i in range(0,length,block)}
            current=bytearray(before)
            for i in range(0,length,block):
                chunk=after[i:i+block]
                if before[i:i+block]==chunk:continue
                off=index.get(hash(chunk))
                if off is None or before[off:off+block]!=chunk:continue
                if moves and moves[-1][0]+moves[-1][2]==i and moves[-1][1]+moves[-1][2]==off:
                    moves[-1][2]+=len(chunk)
                else:moves.append([i,off,len(chunk)])
                current[i:i+block]=chunk
            # An ELF section can move by a non-block-aligned amount. Anchor exact
            # spans on 64 bytes, then extend in either direction before the XOR pass.
            if name==P15:
                def changed_pages():
                    for p in range(0,length,65536):
                        if before[p:p+65536]!=after[p:p+65536]:yield p
                windows=list(changed_pages())
                # Find the most frequent shifts in nearby regions.
                import collections
                offsets=collections.Counter()
                for p in windows:
                    for j in [p+1024,p+16384,p+32768,p+49152]:
                        if j+64>length:continue
                        h=after[j:j+64]
                        if h==before[j:j+64] or len(set(h))<8:continue
                        pos=before.find(h,max(0,j-131072),j+131072)
                        if pos>=0:offsets[pos-j]+=1
                print("offsets",offsets.most_common(8))
                for p in windows:
                    for j in range(p,min(p+65536,length),256):
                        right=after[j:j+256]
                        if right==current[j:j+256]:continue
                        for off,_ in offsets.most_common(12):
                            srcpos=j+off
                            if srcpos<0 or before[srcpos:srcpos+len(right)]!=right:continue
                            if moves and moves[-1][0]+moves[-1][2]==j and moves[-1][1]+moves[-1][2]==srcpos:
                                moves[-1][2]+=len(right)
                            else:moves.append([j,srcpos,len(right)])
                            current[j:j+len(right)]=right
                            break
            for i in range(0,length,65536):
                n=min(length-i,65536)
                left,right=current[i:i+n],after[i:i+n]
                if left==right:continue
                mask=(int.from_bytes(left,"little")^int.from_bytes(right,"little")).to_bytes(n,'little')
                rows.append([i,base64.b64encode(zlib.compress(mask,9)).decode("ascii")])
            edits[name]=dict(moves=moves,rows=rows)
            print(name,len(moves),len(rows))
        path=DATA/'recipe/revision448.json'
        path.write_bytes((json.dumps(dict(changed=changed,edits=edits),sort_keys=True,separators=(',',':'))+'\n').encode('utf-8'))
        print(path.stat().st_size,digest(path))
if __name__=="__main__":create(*map(Path,sys.argv[1:]))
