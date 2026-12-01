"""Package corruption and frozen layout contract checks; no game process required."""
import pathlib, struct, tempfile, unittest, xml.etree.ElementTree as ET, json
from pack_vpk import pack
from check_vpk import read_dir
BASE=pathlib.Path(__file__).resolve().parents[1]
class PackageChecks(unittest.TestCase):
 def test_valid_embedded_and_corrupt_payload(self):
  data=pack({'panorama/test.vxml_c':b'fixture-layout'})
  with tempfile.TemporaryDirectory() as td:
   p=pathlib.Path(td)/'test_dir.vpk';p.write_bytes(data)
   self.assertEqual(list(read_dir(p)),['panorama/test.vxml_c'])
   damaged=bytearray(data);damaged[28+struct.unpack_from('<I',data,8)[0]]^=1;p.write_bytes(damaged)
   with self.assertRaises(ValueError):read_dir(p)
 def test_missing_md5_section_fails_closed(self):
  data=bytearray(pack({'panorama/test.vxml_c':b'fixture-layout'}));struct.pack_into('<I',data,20,0)
  with tempfile.TemporaryDirectory() as td:
   p=pathlib.Path(td)/'test_dir.vpk';p.write_bytes(data[:-48])
   with self.assertRaises(ValueError):read_dir(p)
 def test_frozen_layout_ids_match_source(self):
  manifest=json.loads((BASE/'addon/manifest.json').read_text(encoding='utf8'))
  for name,ids in manifest['layout_ids'].items():
   nodes=ET.parse(BASE/'addon/panorama/layout/custom_game'/f'{name}.xml').iter()
   self.assertEqual(ids,[n.attrib['id'] for n in nodes if 'id' in n.attrib])
if __name__=='__main__':unittest.main()
