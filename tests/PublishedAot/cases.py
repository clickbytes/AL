"""Independent expected wire contract for AL.Runtime protocol 1."""
from dataclasses import dataclass
import json


@dataclass(frozen=True)
class Case:
    name: str
    args: tuple
    raw: bytes
    expected: dict
    exit: int = 0


def measured(n):
    return dict(cells=n,displayed=n)


def cases():
    args=("measure",)
    status=dict(protocol=1,reflection=False,capacity=4,
                modules=[dict(id=i,version="1.0.0",state="running") for i in ("al.grid","al.display")])
    yield Case("actual-status",("status",),b"",status)
    for i,bad in enumerate([(),("unknown",),("status","extra"),("measure","extra")]):
        yield Case(f"operation-{i}",bad,b"",dict(error="usage"),2)
    for x,y in [(1,1),(80,24),(32767,32767),(32767,1),(1,32767)]:
        yield Case(f"grid-{x}-{y}",args,json.dumps(dict(columns=x,rows=y)).encode(),measured(x*y))
    valid=b'{"rows":24,"columns":80}'
    for name,payload in [("bom",b"\xef\xbb\xbf"+valid+b"\r\n"),("spaces",b"\t "+valid),
                         ("max-input",valid.ljust(4096)),("max-input-bom",b"\xef\xbb\xbf"+valid.ljust(4093))]:
        yield Case(name,args,payload,measured(1920))
    for x,y in [(0,1),(1,0),(-1,20),(30,-1),(32768,24),(30,32768),(-2147483648,2147483647)]:
        yield Case(f"range-{x}-{y}",args,json.dumps(dict(columns=x,rows=y)).encode(),dict(error="invalid_grid"),2)
    for i,bad in enumerate([b"",b"null",b"[]",b"{}",b'{"columns":3}',b'{"rows":2}',valid[:-1],
                            valid+valid,valid+b"\x00",b"\xef\xbb\xbf"*2+valid,
                            b'{"rows":1,"columns":2,"other":3}',b'{"rows":1,"columns":2,"rows":3}',
                            b'{"rows":1,"columns":2,"\\u0072ows":1}',b'{"Rows":1,"columns":3}',
                            b'{"rows":1,"columns":3,}',b'{"rows":1,"columns":"3"}',
                            b'{"rows":1,"columns":3.0}',b'{"rows":1,"columns":2147483648}',
                            b'{"rows":1,"columns":null}',b'{"rows":true,"columns":1}',b"\xff",
                            b'{"colu\xffmns":80,"rows":24}', b"["*50+b"]"*50]):
        yield Case(f"malformed-{i}",args,bad,dict(error="invalid_json"),2)
    for i,bad in enumerate([valid.ljust(4097),b"\xef\xbb\xbf"+valid.ljust(4094),b"a"*65536]):
        yield Case(f"oversize-{i}",args,bad,dict(error="input_too_large"),2)
