# Makes pretend Chrome and Firefox folders to test importing from
import json, os, sqlite3, struct, sys, zlib
root = sys.argv[1]
def png(r, g, b):
    c = lambda t, d: struct.pack('>I', len(d)) + t + d + struct.pack('>I', zlib.crc32(t + d))
    return b'\x89PNG\r\n\x1a\n' + c(b'IHDR', struct.pack('>IIBBBBB', 16, 16, 8, 2, 0, 0, 0)) + c(b'IDAT', zlib.compress((b'\0' + bytes([r, g, b]) * 16) * 16)) + c(b'IEND', b'')
u = lambda n, l: {'type': 'url', 'name': n, 'url': l}
f = lambda n, *k: {'type': 'folder', 'name': n, 'children': list(k)}
c = os.path.join(root, r'Google\Chrome\User Data')
for p, bar in (('Default', [u('YouTube', 'https://www.youtube.com/'), f('School', u('Classroom', 'https://classroom.google.com/'), f('Math/Algebra', u('Desmos', 'https://www.desmos.com/calculator'))), u('Café ☕ été', 'https://cafe.test/'), u('Script', 'javascript:alert(1)')]), ('Profile 1', [u('GitHub', 'https://github.com/')])):
    os.makedirs(os.path.join(c, p)); json.dump({'roots': {'bookmark_bar': f('Bookmarks bar', *bar), 'other': f('Other', u('Old', 'https://old.test/')), 'synced': f('Mobile')}}, open(os.path.join(c, p, 'Bookmarks'), 'w', encoding='utf-8'), ensure_ascii=False)
    d = sqlite3.connect(os.path.join(c, p, 'Favicons')); d.executescript('create table icon_mapping(id integer primary key,page_url,icon_id);create table favicon_bitmaps(id integer primary key,icon_id,image_data blob,width)')
    d.execute('insert into icon_mapping values(1,?,7)', ('https://www.youtube.com/feed',)); d.execute('insert into favicon_bitmaps values(1,7,?,16)', (png(230, 30, 30),)); d.commit(); d.close()
json.dump({'profile': {'info_cache': {'Default': {'name': 'Sam'}, 'Profile 1': {'name': 'Work'}}}}, open(os.path.join(c, 'Local State'), 'w'))
p = os.path.join(root, r'Mozilla\Firefox\Profiles\abc.default-release'); os.makedirs(p)
d = sqlite3.connect(os.path.join(p, 'places.sqlite')); d.execute('pragma journal_mode=wal')
d.executescript('create table moz_places(id integer primary key,url);create table moz_bookmarks(id integer primary key,type,fk,parent,position,title,guid)')
d.executemany('insert into moz_places values(?,?)', [(1, 'https://www.wikipedia.org/'), (2, 'https://www.reddit.com/'), (3, 'https://mail.test/')])
d.executemany('insert into moz_bookmarks values(?,?,?,?,?,?,?)', [(1, 2, None, 0, 0, '', 'root________'), (2, 2, None, 1, 0, 'menu', 'menu________'), (3, 2, None, 1, 1, 'toolbar', 'toolbar_____'), (5, 2, None, 1, 3, 'unfiled', 'unfiled_____'), (6, 1, 2, 3, 1, 'Reddit', 'a'), (7, 1, 1, 3, 0, 'Wikipedia ñ', 'b'), (8, 2, None, 3, 2, 'Stuff', 'c'), (9, 1, 3, 8, 0, None, 'd'), (10, 2, None, 1, 4, 'tags', 'tags________'), (11, 1, 1, 10, 0, 'tagged', 'e')]); d.commit()
i = sqlite3.connect(os.path.join(p, 'favicons.sqlite')); i.executescript('create table moz_pages_w_icons(id integer primary key,page_url);create table moz_icons(id integer primary key,width,data blob);create table moz_icons_to_pages(page_id,icon_id)')
i.execute('insert into moz_pages_w_icons values(1,?)', ('https://www.reddit.com/',)); i.execute('insert into moz_icons values(1,32,?)', (png(255, 90, 0),)); i.execute('insert into moz_icons_to_pages values(1,1)'); i.commit()
os._exit(0)  # leaves the newest changes in the -wal file, like a running Firefox
