import requests

res = requests.post('http://localhost:5100/api/auth/login', json={'email':'admin@greenconcretecrm.sa','password':'Admin@123'})
token = res.json()['data']['token']
r = requests.get('http://localhost:5100/api/leads?pageSize=200', headers={'Authorization': 'Bearer ' + token})
items = r.json()['data']['items']
with_phone = [x for x in items if x.get('contactPhone')]
print(f"Total checked: {len(items)}, with phone: {len(with_phone)}")
for x in with_phone[:10]:
    lid = x.get('id')
    name = x.get('projectName') or x.get('companyName') or 'Lead'
    contact = x.get('contactName') or 'Representative'
    phone = x.get('contactPhone')
    print(f"Lead #{lid}: {name[:35]} | Contact: {contact} | Phone: {phone}")
