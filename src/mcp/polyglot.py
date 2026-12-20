from tests import *
c=Mcp()
c.init()
for query,ix in [('Le lancement du produit est repoussé',1),('The seaside holiday plans are confirmed',2),('Qui va envoyer la facture ?',3),('le financement est validé',0)]:
    started=time.perf_counter()
    x=c.call('search_semantic',query=query,meeting_id=id1)
    print(round(time.perf_counter()-started,2),query,[(z['segment']['index'],z['score']) for z in x['items']])
    assert x['items'][0]['segment']['index']==ix
c.close()
